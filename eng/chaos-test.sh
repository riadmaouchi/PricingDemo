#!/usr/bin/env bash
set -euo pipefail

repository_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
kube_context="${KUBE_CONTEXT:-$(kubectl config current-context)}"
desk_url="${DESK_URL:-https://pricing.localtest.me}"
underlying_symbol="${CHAOS_UNDERLYING:-BTC}"
expiry_date="${CHAOS_EXPIRY:?set CHAOS_EXPIRY to a listed expiry date, for example 2026-12-25}"
maximum_gap_seconds="${CHAOS_MAXIMUM_GAP_SECONDS:-15}"
observation_seconds="${CHAOS_OBSERVATION_SECONDS:-120}"
experiments=(${CHAOS_EXPERIMENTS:-kill-one-pricing-silo kill-one-gateway kill-instruments-database-primary slow-messaging-broker partition-silos-from-reference-data saturate-one-silo-cpu})
cookie_jar="$(mktemp)"
trap 'rm -f "${cookie_jar}"; kubectl --context "${kube_context}" -n pricing delete -f "${repository_root}/deploy/chaos/experiments.yaml" --ignore-not-found >/dev/null' EXIT

DESK_URL="${desk_url}" COOKIE_JAR="${cookie_jar}" "${repository_root}/eng/smoke-test-local.sh" >/dev/null
session_cookie="$(python3 - "${cookie_jar}" <<'PY'
import sys
pairs = []
for line in open(sys.argv[1]):
    line = line.rstrip("\n")
    if line.startswith("#HttpOnly_"):
        line = line[len("#HttpOnly_"):]
    elif line.startswith("#") or not line:
        continue
    fields = line.split("\t")
    if len(fields) == 7 and not fields[0].startswith("identity."):
        pairs.append(f"{fields[5]}={fields[6]}")
print("; ".join(pairs))
PY
)"

failures=0
for experiment in "${experiments[@]}"; do
  printf '\n▶ %s (observing %s s, tolerated gap %s s)\n' "${experiment}" "${observation_seconds}" "${maximum_gap_seconds}"
  node "${repository_root}/eng/watch-option-chain.mjs" "${desk_url}" "${session_cookie}" "${underlying_symbol}" "${expiry_date}" "${observation_seconds}" "${maximum_gap_seconds}" &
  watcher=$!
  sleep 15
  python3 - "${repository_root}/deploy/chaos/experiments.yaml" "${experiment}" <<'PY' | kubectl --context "${kube_context}" -n pricing apply -f - >/dev/null
import sys
for document in open(sys.argv[1]).read().split("\n---\n"):
    if f"name: {sys.argv[2]}\n" in document:
        print(document)
PY
  if wait "${watcher}"; then
    echo "  ✔ trader stream survived ${experiment}"
  else
    echo "  ✘ trader stream did not survive ${experiment}"
    failures=$((failures + 1))
  fi
  kubectl --context "${kube_context}" -n pricing delete podchaos,networkchaos,stresschaos "${experiment}" --ignore-not-found >/dev/null
  sleep 20
done

exit "${failures}"
