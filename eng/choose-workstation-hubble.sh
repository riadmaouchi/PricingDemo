#!/usr/bin/env bash
set -euo pipefail

repository_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
export KUBECONFIG="${KUBECONFIG:-${repository_root}/.local/pricing.kubeconfig}"
choice="${1:-}"

case "${choice}" in
  on | off) ;;
  observe)
    kubectl -n kube-system port-forward service/hubble-relay 4245:80 >/dev/null &
    forward=$!
    trap 'kill "${forward}"' EXIT
    sleep 2
    hubble observe --server localhost:4245 --namespace pricing --follow "${@:2}"
    exit 0
    ;;
  ui)
    echo "Hubble UI on http://localhost:12000 (Ctrl+C to stop)"
    kubectl -n kube-system port-forward service/hubble-ui 12000:80
    exit 0
    ;;
  *)
    echo "usage: mise run platform:hubble on|off|observe [hubble observe flags]|ui (currently $(kubectl -n pricing-clusters get cluster pricing -o jsonpath='{.metadata.labels.pricing\.platform/hubble}' 2>/dev/null || echo off))" >&2
    exit 2
    ;;
esac

kubectl apply --server-side -f "${repository_root}/deploy/cluster-api/cluster-addons.yaml" >/dev/null
kubectl -n pricing-clusters label cluster pricing "pricing.platform/hubble=${choice}" --overwrite >/dev/null
echo "Cilium values rendered again by Cluster API (Hubble ${choice}); waiting for the Cilium release"
for attempt in $(seq 1 60); do
  revision_ready="$(kubectl -n pricing-clusters get helmreleaseproxies -l helmreleaseproxy.addons.cluster.x-k8s.io/helmchartproxy-name=cilium -o jsonpath='{.items[0].status.conditions[?(@.type=="Ready")].status}' 2>/dev/null || true)"
  relay="$(kubectl -n kube-system get deployment hubble-relay -o jsonpath='{.status.availableReplicas}' 2>/dev/null || true)"
  if [[ "${revision_ready}" == "True" && ( ( "${choice}" == "on" && "${relay}" == "1" ) || ( "${choice}" == "off" && -z "${relay}" ) ) ]]; then
    echo "Hubble ${choice}"
    exit 0
  fi
  sleep 5
done
echo "Cilium did not converge within 5 minutes; read kubectl -n pricing-clusters describe helmreleaseproxies and the cilium pods" >&2
exit 1
