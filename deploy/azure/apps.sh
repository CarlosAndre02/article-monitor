#!/usr/bin/env bash
# Starts or stops the environment's container apps and waits for each one (docs/azure.md). Used by the workflows and
# by hand, with RG set to the environment's resource group:
#
#   deploy/azure/apps.sh start|stop [app...]      the three apps when none is named
#
# The CLI has no command for it, so the call goes to the API. Waiting keeps worker and bot from ever running twice: the
# deploy stops them, and only applies the Bicep once they are down (ADR 0019).
set -euo pipefail

readonly API_VERSION=2026-07-01
# The bot calls the API: the API comes up first and goes down last.
readonly START_ORDER=(article-monitor-api article-monitor-worker article-monitor-bot)
readonly STOP_ORDER=(article-monitor-bot article-monitor-worker article-monitor-api)
readonly TIMEOUT_SECONDS=300
readonly POLL_SECONDS=5

main() {
  [[ $# -ge 1 ]] || usage
  : "${RG:?Set RG to the resource group of the environment.}"
  local action="$1"
  shift
  local apps=("$@")
  case "$action" in
    start) [[ ${#apps[@]} -gt 0 ]] || apps=("${START_ORDER[@]}") ;;
    stop) [[ ${#apps[@]} -gt 0 ]] || apps=("${STOP_ORDER[@]}") ;;
    *) usage ;;
  esac
  local app
  for app in "${apps[@]}"; do
    switch_app "$action" "$app"
  done
}

usage() {
  echo >&2 "Usage: RG=<resource group> $0 start|stop [app...]"
  exit 2
}

# An app already in the asked state is left alone, so running it twice (the nightly stop) changes nothing.
switch_app() {
  local action="$1" app="$2" id expected
  id="$(az containerapp show -g "$RG" -n "$app" --query id -o tsv)"
  expected="$([[ "$action" == start ]] && echo Running || echo Stopped)/Succeeded"
  if [[ "$(app_state "$id")" == "$expected" ]]; then
    echo "$app: already ${expected%/*}"
    return
  fi
  az rest --method post --url "$id/$action?api-version=$API_VERSION" -o none
  wait_for "$id" "$expected"
  echo "$app: $action"
}

# The running status changes before the operation ends, and the app refuses any change until it does: waiting for
# both lets the next step (the Bicep, in the deploy) change the app.
wait_for() {
  local id="$1" expected="$2" state deadline=$((SECONDS + TIMEOUT_SECONDS))
  while true; do
    state="$(app_state "$id")"
    [[ "$state" == "$expected" ]] && return
    if [[ "$state" == */Failed ]]; then
      echo >&2 "${id##*/}: the operation failed ($state)."
      exit 1
    fi
    if ((SECONDS >= deadline)); then
      echo >&2 "${id##*/} is still $state after ${TIMEOUT_SECONDS}s, not $expected."
      exit 1
    fi
    sleep "$POLL_SECONDS"
  done
}

# <running status>/<provisioning state>, e.g. Stopped/Succeeded.
app_state() {
  az rest --method get --url "$1?api-version=$API_VERSION" \
    --query "join('/', [properties.runningStatus, properties.provisioningState])" -o tsv
}

main "$@"
