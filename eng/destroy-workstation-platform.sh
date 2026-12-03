#!/usr/bin/env bash
set -euo pipefail

repository_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
eval "$(mise --cd "${repository_root}" env --shell bash)"
podman_machine="${PRICING_PODMAN_MACHINE:-pricing}"
export KIND_EXPERIMENTAL_PROVIDER=podman

if podman machine inspect "${podman_machine}" >/dev/null 2>&1; then
  podman machine stop "${podman_machine}" >/dev/null 2>&1 || true
  podman machine rm --force "${podman_machine}"
fi
if [[ -f "${repository_root}/.local/gateway-port-forward.pid" ]]; then
  kill "$(cat "${repository_root}/.local/gateway-port-forward.pid")" 2>/dev/null || true
  pkill -f "port-forward.*8443:443" 2>/dev/null || true
  rm -f "${repository_root}/.local/gateway-port-forward.pid"
fi
podman rm --force pricing-gateway-proxy >/dev/null 2>&1 || true
rm -f "${repository_root}/.local/"*.kubeconfig
