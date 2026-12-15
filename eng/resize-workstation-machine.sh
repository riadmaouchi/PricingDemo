#!/usr/bin/env bash
set -euo pipefail

repository_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
if command -v mise >/dev/null 2>&1; then eval "$(mise --cd "${repository_root}" env --shell bash)"; fi
state_directory="${repository_root}/.local"
machine_name="pricing"
wanted_megabytes="${PRICING_MACHINE_MEMORY_MB:-12288}"
api_server_memory_limit="${PRICING_API_SERVER_MEMORY_LIMIT:-1536MiB}"
delivery_lock="${state_directory}/delivery.lock"

announce() { printf '\n\033[1;34m▶ %s\033[0m\n' "$1"; }

mkdir -p "${state_directory}"
if ! mkdir "${delivery_lock}" 2>/dev/null; then
  holder="$(cat "${delivery_lock}/pid" 2>/dev/null || true)"
  if [[ -n "${holder}" ]] && kill -0 "${holder}" 2>/dev/null; then
    echo "A delivery (process ${holder}) is running: resize the machine once it is over" >&2
    exit 1
  fi
  rm -rf "${delivery_lock}"
  mkdir "${delivery_lock}"
fi
echo $$ > "${delivery_lock}/pid"
trap 'rm -rf "${delivery_lock}"' EXIT

control_plane_nodes() {
  for node in $(podman ps --filter label=io.x-k8s.kind.cluster=pricing --format '{{.Names}}'); do
    if podman exec "${node}" test -f /etc/kubernetes/manifests/kube-apiserver.yaml; then echo "${node}"; fi
  done
}

announce "kube-apiserver heap capped at ${api_server_memory_limit} (GOMEMLIMIT), as the ClusterClass declares for new clusters"
for node in $(control_plane_nodes); do
  manifest="$(mktemp)"
  podman cp "${node}:/etc/kubernetes/manifests/kube-apiserver.yaml" "${manifest}"
  if uv run --quiet --no-project --python 3.14 --with pyyaml==6.0.4 python - "${manifest}" "${api_server_memory_limit}" <<'PYTHON'
import sys, yaml
path, limit = sys.argv[1], sys.argv[2]
pod = yaml.safe_load(open(path))
container = pod["spec"]["containers"][0]
environment = [variable for variable in container.get("env", []) if variable["name"] != "GOMEMLIMIT"]
if {"name": "GOMEMLIMIT", "value": limit} in container.get("env", []):
    sys.exit(1)
container["env"] = environment + [{"name": "GOMEMLIMIT", "value": limit}]
yaml.safe_dump(pod, open(path, "w"), sort_keys=False)
PYTHON
  then
    podman cp "${manifest}" "${node}:/etc/kubernetes/manifests/kube-apiserver.yaml"
    echo "${node}: kube-apiserver restarts with GOMEMLIMIT=${api_server_memory_limit}"
  else
    echo "${node}: already capped"
  fi
  rm -f "${manifest}"
done

current_megabytes="$(podman machine inspect "${machine_name}" --format '{{.Resources.Memory}}')"
if (( current_megabytes >= wanted_megabytes )); then
  announce "Podman machine ${machine_name} already has ${current_megabytes} MB"
  exit 0
fi

announce "Podman machine ${machine_name}: ${current_megabytes} MB → ${wanted_megabytes} MB (the platform stops and starts again)"
node "${repository_root}/eng/stopWorkstationPlatformCommand.ts"
podman machine stop "${machine_name}"
podman machine set --memory "${wanted_megabytes}" "${machine_name}"
rm -rf "${delivery_lock}"
trap - EXIT
node "${repository_root}/eng/startWorkstationPlatformCommand.ts"
