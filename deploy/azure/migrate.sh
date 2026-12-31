#!/usr/bin/env bash
# Runs the migrations of an image in the environment's job and waits for the result (ADR 0019). Used by the deploy
# workflow and by hand, with RG set to the environment's resource group:
#
#   deploy/azure/migrate.sh <migrate image>
#
# It points the job at the image before running it; the Bicep applied right after puts the job back in step with the
# code. The bundle only applies the pending migrations, so running it again changes nothing.
set -euo pipefail

readonly JOB=article-monitor-migrate
# The job's replicaTimeout is 600 s; the rest covers pulling the image and starting the replica.
readonly TIMEOUT_SECONDS=900
readonly POLL_SECONDS=10

main() {
  [[ $# -eq 1 ]] || { echo >&2 "Usage: RG=<resource group> $0 <migrate image>"; exit 2; }
  : "${RG:?Set RG to the resource group of the environment.}"
  az containerapp job update -g "$RG" -n "$JOB" --image "$1" -o none
  local execution
  execution="$(az containerapp job start -g "$RG" -n "$JOB" --query name -o tsv)"
  echo "Migration execution $execution started."
  wait_for "$execution"
}

wait_for() {
  local execution="$1" status deadline=$((SECONDS + TIMEOUT_SECONDS))
  while true; do
    status="$(az containerapp job execution show -g "$RG" -n "$JOB" --job-execution-name "$execution" \
      --query properties.status -o tsv)"
    case "$status" in
      Succeeded)
        echo "Migrations applied."
        return
        ;;
      Failed | Stopped | Degraded)
        echo >&2 "Migration execution $execution ended as $status. Its output is in ContainerAppConsoleLogs_CL."
        exit 1
        ;;
    esac
    if ((SECONDS >= deadline)); then
      echo >&2 "Migration execution $execution is still $status after ${TIMEOUT_SECONDS}s."
      exit 1
    fi
    sleep "$POLL_SECONDS"
  done
}

main "$@"
