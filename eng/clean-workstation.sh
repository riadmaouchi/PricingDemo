#!/usr/bin/env bash
set -euo pipefail

repository_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
if command -v mise >/dev/null 2>&1; then eval "$(mise --cd "${repository_root}" env --shell bash)"; fi
state_directory="${repository_root}/.local"
machine_name="pricing"
registry_name="pricing-registry"
registry_url="http://127.0.0.1:${PRICING_REGISTRY_PORT:-5101}"
delivered_tags_files=("${state_directory}/image-tags.yaml" "${state_directory}/image-tags.previous.yaml")
manifest_media_types="application/vnd.oci.image.index.v1+json,application/vnd.oci.image.manifest.v1+json,application/vnd.docker.distribution.manifest.list.v2+json,application/vnd.docker.distribution.manifest.v2+json"

announce() { printf '\n\033[1;34m▶ %s\033[0m\n' "$1"; }
free_gigabytes() { df -k "${repository_root}" | awk 'NR == 2 { print int($4 / 1048576) }'; }
machine_is_running() { [[ "$(podman machine inspect "${machine_name}" --format '{{.State}}' 2>/dev/null)" == "running" ]]; }

announce "Free space on the workstation before cleaning: $(free_gigabytes) GB"

announce "Regenerable outputs of the repository (mutation reports, browser test results, former single-file renders), keeping the incremental mutation results"
rm -rf "${repository_root}"/tests/*/StrykerOutput "${repository_root}"/web/test-results "${repository_root}"/web/playwright-report \
  "${repository_root}"/web/reports/mutation "${repository_root}"/web/.stryker-tmp "${state_directory}/workstation-render.yaml"
find "${state_directory}/rendered" -maxdepth 1 -type f -name '*.yaml' -delete 2>/dev/null || true

if ! machine_is_running; then
  announce "Podman machine ${machine_name} is stopped: its disk is cleaned the next time it runs"
  announce "Free space on the workstation after cleaning: $(free_gigabytes) GB"
  exit 0
fi

machine_socket="$(podman machine inspect "${machine_name}" --format '{{.ConnectionInfo.PodmanSocket.Path}}')"

maximum_dagger_cache_gigabytes="${PRICING_MAXIMUM_DAGGER_CACHE_GIGABYTES:-15}"
announce "Dagger engine cache (at most ${maximum_dagger_cache_gigabytes} GB, rebuilt on the next Dagger call)"
for engine in $(podman ps --all --filter name=dagger-engine --format '{{.Names}}'); do
  cache_volume="$(podman inspect "${engine}" --format '{{range .Mounts}}{{if eq .Destination "/var/lib/dagger"}}{{.Name}}{{end}}{{end}}')"
  cache_path="$(podman volume inspect "${cache_volume}" --format '{{.Mountpoint}}' 2>/dev/null || true)"
  cache_gigabytes="$(podman machine ssh "${machine_name}" sudo du -sk "${cache_path}" 2>/dev/null | awk '{ print int($1 / 1048576) }')"
  restarts="$(podman inspect "${engine}" --format '{{.RestartCount}}')"
  if (( restarts > 20 )); then
    podman rm --force "${engine}" >/dev/null
    [[ -n "${cache_volume}" ]] && podman volume rm --force "${cache_volume}" >/dev/null
    echo "removed ${engine} and its ${cache_gigabytes:-?} GB cache (restarted ${restarts} times)"
  elif (( ${cache_gigabytes:-0} > maximum_dagger_cache_gigabytes )) && DOCKER_HOST="unix://${machine_socket}" DAGGER_NO_NAG=1 timeout 300 dagger core engine local-cache prune >/dev/null 2>&1; then
    echo "pruned the ${cache_gigabytes} GB cache of ${engine}, above the ${maximum_dagger_cache_gigabytes} GB cap"
  else
    echo "kept the ${cache_gigabytes:-?} GB cache of ${engine}: Dagger calls reuse it"
  fi
done

announce "Images neither delivered now nor in the previous delivery, removed from the local registry"
if podman container exists "${registry_name}" \
  && podman inspect "${registry_name}" --format '{{range .Config.Env}}{{println .}}{{end}}' | grep -q '^REGISTRY_STORAGE_DELETE_ENABLED=true$' \
  && curl -fsS "${registry_url}/v2/" >/dev/null 2>&1; then
  kept_tags="$(cat "${delivered_tags_files[@]}" 2>/dev/null | sed -n 's/^  [A-Za-z]*: //p' | sort -u | paste -sd, -)"
  removed_builds=0
  for repository in $(curl -fsS "${registry_url}/v2/_catalog?n=1000" | python3 -c 'import json, sys; print("\n".join(json.load(sys.stdin).get("repositories") or []))'); do
    obsolete_builds="$(curl -fsS "${registry_url}/v2/${repository}/tags/list" | python3 -c '
import json, sys
kept = set(filter(None, sys.argv[1].split(",")))
tags = json.load(sys.stdin).get("tags") or []
print("\n".join(tag for tag in tags if (tag.startswith("build-") or tag.startswith("c-")) and tag not in kept))' "${kept_tags}")"
    if [[ -z "${kept_tags}" ]]; then obsolete_builds=""; fi
    for tag in ${obsolete_builds}; do
      digest="$(curl -fsSI -H "Accept: ${manifest_media_types}" "${registry_url}/v2/${repository}/manifests/${tag}" | awk 'tolower($1) == "docker-content-digest:" { print $2 }' | tr -d '\r')"
      if [[ -n "${digest}" ]] && curl -fsS -X DELETE "${registry_url}/v2/${repository}/manifests/${digest}" >/dev/null; then
        echo "removed ${repository}:${tag}"
        removed_builds=$((removed_builds + 1))
      fi
    done
  done
  if (( removed_builds > 0 )); then
    podman exec "${registry_name}" registry garbage-collect /etc/distribution/config.yml --delete-untagged >/dev/null \
      || echo "registry garbage collection failed; layers are reclaimed on the next cleaning"
  fi
else
  echo "Registry ${registry_name} does not allow deletions yet; the next platform:create recreates it with deletions enabled"
fi

announce "Images the running cluster nodes no longer use"
for node in $(podman ps --filter label=io.x-k8s.kind.cluster=pricing --format '{{.Names}}'); do
  podman exec "${node}" crictl rmi --prune >/dev/null 2>&1 && echo "pruned ${node}"
done

announce "Podman images no container uses"
podman image prune --all --force >/dev/null 2>&1 || echo "some images are still held by a container (podman ps --all --external): kept, cleaning goes on"

announce "Space freed inside the machine handed back to macOS"
podman machine ssh "${machine_name}" sudo fstrim --all --verbose 2>/dev/null || echo "fstrim is not available in the machine"

announce "Free space on the workstation after cleaning: $(free_gigabytes) GB"
