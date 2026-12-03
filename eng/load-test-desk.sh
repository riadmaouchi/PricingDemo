#!/usr/bin/env bash
set -euo pipefail

repository_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
desk_url="${DESK_URL:-https://pricing.localtest.me:8443}"
traders="${1:-50}"
hold_seconds="${2:-120}"
ramp_seconds="${RAMP_SECONDS:-60}"
results="${repository_root}/.local/load"
export KUBECONFIG="${KUBECONFIG:-${repository_root}/.local/pricing.kubeconfig}"

usage_of() {
  podman exec "$(podman ps --filter label=io.x-k8s.kind.cluster=pricing --format '{{.Names}}' | grep worker | head -1)" crictl stats -o json 2>/dev/null \
    | python3 -c '
import json, sys
for stat in json.load(sys.stdin)["stats"]:
    pod = stat["attributes"]["labels"].get("io.kubernetes.pod.name", "")
    if pod.startswith(("gateway", "pricing-silo")) and stat["attributes"]["labels"].get("io.kubernetes.container.name"):
        cpu = int((stat.get("cpu") or {}).get("usageNanoCores", {}).get("value") or 0) / 1e9
        memory = int((stat.get("memory") or {}).get("workingSetBytes", {}).get("value") or 0) // 2**20
        if memory > 0: print(f"  {pod[:40]:40} {cpu:5.2f} core {memory:5d} MB")'
}

if (( traders > 200 )); then
  echo "The workstation realm holds 200 load test traders (identity.loadTestTraders)" >&2
  exit 2
fi

"${repository_root}/eng/sync-workstation-clock.sh"
mkdir -p "${results}"
echo "At rest:"
usage_of

DESK_URL="${desk_url}" TRADERS="${traders}" RAMP_SECONDS="${ramp_seconds}" HOLD_SECONDS="${hold_seconds}" \
  mise exec -- k6 run --quiet --summary-export "${results}/summary.json" "${repository_root}/web/load/deskTraders.ts" &
load=$!
sleep "${ramp_seconds}"
samples="${SAMPLES:-3}"
for sample in $(seq 1 "${samples}"); do
  echo "With ${traders} traders, sample ${sample}/${samples}:"
  usage_of
  (( sample < samples )) && sleep $(( hold_seconds / samples ))
done
wait "${load}"
