#!/usr/bin/env bash
set -euo pipefail

repository_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
if command -v mise >/dev/null 2>&1; then eval "$(mise --cd "${repository_root}" env --shell bash)"; fi
machine_name="pricing"
bridge_address="10.88.0.1"
api_port="2375"
service_unit="pricing-podman-tcp-api"
only_project="${1:-}"

stop_tcp_api() { podman machine ssh "${machine_name}" "sudo systemctl stop ${service_unit} >/dev/null 2>&1 || true"; }
trap stop_tcp_api EXIT

cd "${repository_root}"
machine_socket="$(podman machine inspect "${machine_name}" --format '{{.ConnectionInfo.PodmanSocket.Path}}')"

echo "Starting the Dagger engine, whose container brings the Podman bridge ${bridge_address} up"
DOCKER_HOST="unix://${machine_socket}" DAGGER_NO_NAG=1 dagger core version >/dev/null
for attempt in $(seq 1 30); do
  podman machine ssh "${machine_name}" "ip -4 address show | grep -q 'inet ${bridge_address}/'" && break
  if (( attempt == 30 )); then
    echo "The Podman bridge ${bridge_address} did not come up with the Dagger engine" >&2
    exit 1
  fi
  sleep 1
done

echo "Podman API on tcp://${bridge_address}:${api_port}, only for this run: Dagger cannot relay the answer of docker start through a forwarded socket"
podman machine ssh "${machine_name}" "sudo systemctl stop ${service_unit} >/dev/null 2>&1; sudo systemd-run --quiet --collect --unit=${service_unit} podman system service --time=0 tcp://${bridge_address}:${api_port}"
for attempt in $(seq 1 30); do
  podman machine ssh "${machine_name}" "curl -fs http://${bridge_address}:${api_port}/_ping >/dev/null" && break
  if (( attempt == 30 )); then
    echo "The Podman API did not answer on ${bridge_address}:${api_port}; read: podman machine ssh ${machine_name} sudo journalctl -u ${service_unit}" >&2
    exit 1
  fi
  sleep 1
done
DOCKER_HOST="unix://${machine_socket}" DAGGER_NO_NAG=1 dagger call integration-tests \
  --docker-host="tcp://${bridge_address}:${api_port}" \
  --testcontainers-host="${bridge_address}" \
  ${only_project:+--only-project="${only_project}"}
