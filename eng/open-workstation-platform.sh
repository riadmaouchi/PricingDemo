#!/usr/bin/env bash
set -euo pipefail

repository_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
eval "$(mise --cd "${repository_root}" env --shell bash)"
export KUBECONFIG="${repository_root}/.local/pricing.kubeconfig"
public_host="pricing.localtest.me"
public_https_port="8443"

gateway_proxy_image="docker.io/alpine/socat:1.8.1.3"
gateway_service="$(kubectl -n envoy-gateway-system get service -l gateway.envoyproxy.io/owning-gateway-name -o jsonpath='{.items[0].metadata.name}')"
gateway_node_port="$(kubectl -n envoy-gateway-system get service "${gateway_service}" -o jsonpath='{.spec.ports[?(@.port==443)].nodePort}')"
gateway_node_address="$(kubectl get nodes -l '!node-role.kubernetes.io/control-plane' -o jsonpath='{.items[0].status.addresses[?(@.type=="InternalIP")].address}')"
gateway_target="${gateway_node_address}:${gateway_node_port}"
if [[ -z "${gateway_node_port}" ]]; then
  echo "the gateway service ${gateway_service} has no node port: is gatewayServiceType NodePort in the workstation environment?" >&2
  exit 1
fi
if [[ -f "${repository_root}/.local/gateway-port-forward.pid" ]]; then
  kill "$(cat "${repository_root}/.local/gateway-port-forward.pid")" 2>/dev/null || true
  pkill -f "port-forward.*${public_https_port}:443" 2>/dev/null || true
  rm -f "${repository_root}/.local/gateway-port-forward.pid"
fi
if [[ "$(podman inspect pricing-gateway-proxy --format '{{index .Config.Labels "pricing.platform/target"}}' 2>/dev/null)" != "${gateway_target}" ]]; then
  podman rm --force pricing-gateway-proxy >/dev/null 2>&1 || true
  podman run -d --restart=always --name pricing-gateway-proxy --network kind \
    --label "pricing.platform/target=${gateway_target}" \
    -p "127.0.0.1:${public_https_port}:${public_https_port}" \
    "${gateway_proxy_image}" "tcp-listen:${public_https_port},fork,reuseaddr" "tcp-connect:${gateway_target}" >/dev/null
fi
podman start pricing-gateway-proxy >/dev/null
for _ in $(seq 1 30); do
  curl -sk -o /dev/null --max-time 2 "https://${public_host}:${public_https_port}/" && break
  sleep 1
done
argocd_password="$(kubectl -n argocd get secret argocd-initial-admin-secret -o jsonpath='{.data.password}' | base64 --decode)"
grafana_password="$( (kubectl -n monitoring get secret grafana-admin -o jsonpath='{.data.admin-password}' 2>/dev/null || kubectl -n monitoring get secret kube-prometheus-stack-grafana -o jsonpath='{.data.admin-password}' 2>/dev/null || true) | base64 --decode)"
if [[ "$(cat "${repository_root}/.local/monitoring" 2>/dev/null)" == "on" ]]; then
  grafana_access="https://grafana.${public_host}:${public_https_port}          (admin / ${grafana_password:-not generated yet})"
else
  grafana_access="off on the workstation; turn it on with: mise run platform:monitoring on"
fi
keycloak_password="$(kubectl -n pricing get secret pricing-platform-oidc-clients -o jsonpath='{.data.keycloak-admin}' | base64 --decode)"

cat <<SUMMARY

  Desk UI          https://${public_host}:${public_https_port}
  Identity         https://identity.${public_host}:${public_https_port}/admin   (platform-admin / ${keycloak_password})
  Grafana          ${grafana_access}
  Argo CD          kubectl -n argocd port-forward service/argo-cd-argocd-server 8081:80 -> http://localhost:8081 (admin / ${argocd_password})
  Trader account   trader / trader (password change required at first sign-in)
  Kubeconfig       export KUBECONFIG=${KUBECONFIG}
SUMMARY
