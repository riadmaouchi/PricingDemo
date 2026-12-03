#!/usr/bin/env bash
set -euo pipefail

podman_machine="${PRICING_PODMAN_MACHINE:-pricing}"
maximum_skew_seconds="${PRICING_MAXIMUM_CLOCK_SKEW_SECONDS:-2}"

skew_seconds() {
  local machine_seconds
  machine_seconds="$(podman machine ssh "${podman_machine}" date +%s 2>/dev/null | tr -d '\r')"
  echo $(( $(date +%s) - machine_seconds ))
}

skew="$(skew_seconds)"
if (( ${skew#-} <= maximum_skew_seconds )); then
  echo "Machine clock within ${maximum_skew_seconds} s of the Mac (${skew} s)"
  exit 0
fi

echo "Machine clock ${skew} s behind the Mac (frozen while the Mac slept): synchronising it again"
podman machine ssh "${podman_machine}" "sudo systemctl restart chronyd && sudo chronyc -a 'burst 4/4' >/dev/null && sleep 8 && sudo chronyc -a makestep >/dev/null" >/dev/null
skew="$(skew_seconds)"
if (( ${skew#-} > maximum_skew_seconds )); then
  echo "Machine clock still ${skew} s away from the Mac: OIDC sign-in and quote validities fail until it is fixed" >&2
  exit 1
fi
echo "Machine clock synchronised (${skew} s)"
