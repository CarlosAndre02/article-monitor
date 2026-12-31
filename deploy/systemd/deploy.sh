#!/usr/bin/env bash
# Publishes the worker, the API and the bot from the working tree and (re)starts them as systemd user services, which
# start at boot. The services run copies: rerun this after any change to the code, the units or the user-secrets.
#
# The database migrations run before the services stop, so a failure in the build or in a migration leaves the running
# version untouched.
set -euo pipefail

readonly REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
readonly SOURCE_DIR="$REPO_ROOT/deploy/systemd"
readonly INSTALL_DIR="$HOME/.local/share/article-monitor"
readonly STAGING_DIR="$INSTALL_DIR.staging"
readonly CONFIG_DIR="$HOME/.config/article-monitor"
readonly UNIT_DIR="$HOME/.config/systemd/user"
readonly PROCESSES=(worker api bot)
readonly UNITS=(article-monitor-worker.service article-monitor-api.service article-monitor-bot.service)

main() {
  cd "$REPO_ROOT"
  warn_without_linger
  publish
  migrate_database
  write_config
  install_units
  systemctl --user stop "${UNITS[@]}"
  rm -rf "${INSTALL_DIR:?}"
  mv "$STAGING_DIR" "$INSTALL_DIR"
  systemctl --user enable --now "${UNITS[@]}"
  systemctl --user --no-pager list-units "${UNITS[@]}"
  echo "Logs: journalctl --user -u 'article-monitor-*' -f"
}

warn_without_linger() {
  [[ "$(loginctl show-user "$USER" --property=Linger --value)" == yes ]] && return
  echo >&2 "Linger is off, so the services start at login instead of at boot. Turn it on: loginctl enable-linger"
}

publish() {
  rm -rf "${STAGING_DIR:?}"
  for process in "${PROCESSES[@]}"; do
    echo "Publishing the ${process}..."
    dotnet publish "src/ArticleMonitor.${process^}" --configuration Release --output "$STAGING_DIR/$process" \
      --nologo --verbosity quiet
  done
}

migrate_database() {
  echo "Applying the migrations..."
  dotnet tool restore > /dev/null
  dotnet ef database update --project src/ArticleMonitor.Infrastructure --startup-project src/ArticleMonitor.Worker
}

write_config() {
  mkdir -p --mode=700 "$CONFIG_DIR"
  cp "$SOURCE_DIR/common.env" "$CONFIG_DIR/common.env"
  # Written aside and moved, so a failure never leaves the services with half the secrets.
  (umask 077 && user_secrets_as_env > "$CONFIG_DIR/secrets.env.tmp")
  mv "$CONFIG_DIR/secrets.env.tmp" "$CONFIG_DIR/secrets.env"
}

# The three processes share one UserSecretsId. A "Section:Key = value" line becomes Section__Key="value", quoted
# with systemd's escapes so a value can hold any character.
user_secrets_as_env() {
  local line key value
  dotnet user-secrets list --project src/ArticleMonitor.Worker | while IFS= read -r line; do
    # Never print the line: it holds a secret.
    [[ "$line" == *" = "* ]] || { echo >&2 "Unexpected output from dotnet user-secrets list."; return 1; }
    key="${line%% = *}"
    value="${line#* = }"
    value="${value//\\/\\\\}"
    value="${value//\"/\\\"}"
    value="${value//\$/\\\$}"
    value="${value//\`/\\\`}"
    printf '%s="%s"\n' "${key//:/__}" "$value"
  done
}

install_units() {
  mkdir -p "$UNIT_DIR"
  cp "$SOURCE_DIR"/*.service "$UNIT_DIR/"
  systemctl --user daemon-reload
}

main "$@"
