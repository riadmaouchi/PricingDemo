#!/usr/bin/env bash
set -euo pipefail

repository_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
if command -v mise >/dev/null 2>&1; then eval "$(mise --cd "${repository_root}" env --shell bash)"; fi
timeout_minutes="${1:-30}"
deadline=$(( $(date +%s) + timeout_minutes * 60 ))

while true; do
  printf '\n%s\n' "$(date +%T)"
  if uv run --quiet --no-project --python 3.14 "${repository_root}/eng/platform_delivery.py"; then
    exit 0
  fi
  if (( $(date +%s) > deadline )); then
    echo "Platform not delivered after ${timeout_minutes} minutes; read the logs of the pods listed above" >&2
    exit 1
  fi
  sleep 60
done
