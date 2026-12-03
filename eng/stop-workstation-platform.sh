#!/usr/bin/env bash
set -euo pipefail

repository_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
node_addresses_file="${repository_root}/.local/node-addresses"

for node in $(podman ps --filter label=io.x-k8s.kind.cluster=pricing --format '{{.Names}}'); do
  grep -q "^${node} " "${node_addresses_file}" 2>/dev/null || printf '%s %s\n' "${node}" "$(podman inspect "${node}" --format '{{range .NetworkSettings.Networks}}{{.IPAddress}}{{end}}')" >> "${node_addresses_file}"
done
podman stop pricing-gateway-proxy >/dev/null 2>&1 || true
nodes="$(podman ps --filter label=io.x-k8s.kind.cluster=pricing --format '{{.Names}}')"
if [[ -n "${nodes}" ]]; then
  podman stop ${nodes} >/dev/null
fi
echo "Kubernetes platform stopped; its nodes keep their state and addresses. Start it again with: mise run platform:start"
