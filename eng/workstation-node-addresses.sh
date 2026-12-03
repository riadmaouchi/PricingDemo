#!/usr/bin/env bash

record_node_addresses() {
  local addresses_file="$1" node
  : > "${addresses_file}.tmp"
  for node in $(podman ps --filter label=io.x-k8s.kind.cluster=pricing --format '{{.Names}}'); do
    printf '%s %s %s\n' "${node}" \
      "$(podman inspect "${node}" --format '{{range .NetworkSettings.Networks}}{{.IPAddress}}{{end}}')" \
      "$(podman inspect "${node}" --format '{{range .NetworkSettings.Networks}}{{.GlobalIPv6Address}}{{end}}')" >> "${addresses_file}.tmp"
  done
  mv "${addresses_file}.tmp" "${addresses_file}"
}

restart_stopped_nodes_on_their_addresses() {
  local addresses_file="$1" node ipv4 ipv6
  [[ -s "${addresses_file}" ]] || return 0
  while read -r node ipv4 ipv6; do
    if [[ "$(podman inspect "${node}" --format '{{.State.Status}}' 2>/dev/null)" != "exited" ]]; then
      continue
    fi
    podman network disconnect kind "${node}" >/dev/null 2>&1 || true
    podman network connect --ip "${ipv4}" ${ipv6:+--ip6 "${ipv6}"} --alias "${node}" kind "${node}"
    podman start "${node}" >/dev/null
  done < "${addresses_file}"
}
