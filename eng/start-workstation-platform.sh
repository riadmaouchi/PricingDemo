#!/usr/bin/env bash
set -euo pipefail

repository_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
node_addresses_file="${repository_root}/.local/node-addresses"

[[ -s "${node_addresses_file}" ]] || { echo "no recorded platform: run mise run platform:create" >&2; exit 1; }
podman_machine="${PRICING_PODMAN_MACHINE:-pricing}"
if [[ "$(podman machine inspect "${podman_machine}" --format '{{.State}}' 2>/dev/null)" != "running" ]]; then
  podman machine start "${podman_machine}"
fi
podman system connection default "${podman_machine}-root"
"${repository_root}/eng/sync-workstation-clock.sh"
if podman container exists pricing-registry && [[ "$(podman inspect pricing-registry --format '{{.State.Running}}')" != "true" ]]; then
  podman start pricing-registry >/dev/null
  echo "Local registry pricing-registry started: the nodes pull every platform image from it"
fi
source "${repository_root}/eng/workstation-node-addresses.sh"
restart_stopped_nodes_on_their_addresses "${node_addresses_file}"
export KUBECONFIG="${repository_root}/.local/pricing.kubeconfig"
for attempt in $(seq 1 90); do
  kubectl get --raw /readyz --request-timeout=10s >/dev/null 2>&1 && break
  if (( attempt == 90 )); then
    echo "The API server of cluster 'pricing' did not become ready: read 'podman logs' of the control plane" >&2
    exit 1
  fi
  sleep 5
done
"${repository_root}/eng/follow-platform-delivery.sh" 20
"${repository_root}/eng/open-workstation-platform.sh"
