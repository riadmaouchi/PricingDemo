#!/usr/bin/env bash
set -euo pipefail

repository_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
kube_context="${KUBE_CONTEXT:-$(kubectl config current-context)}"
deployment_environment="${PRICING_ENVIRONMENT:-local}"
image_tag="local"
container_runtime_identifier="linux-$( [[ "$(uname -m)" == "arm64" || "$(uname -m)" == "aarch64" ]] && echo arm64 || echo x64 )"
image_registry="${IMAGE_REGISTRY:-}"
cluster_image_registry="${CLUSTER_IMAGE_REGISTRY:-pricing}"
helmfile_image="ghcr.io/helmfile/helmfile:v1.8.5"
services=(
  "src/Instruments/Instruments.Api:instruments-api"
  "src/PricingParameters/PricingParameters.Api:pricing-parameters-api"
  "src/Positions/Positions.Api:positions-api"
  "src/RequestHistory/RequestHistory.Api:request-history-api"
  "src/MarketData/MarketData.Feeder:market-data-feeder"
  "src/Pricing/Pricing.Silo:pricing-silo"
  "src/Gateway/Gateway:gateway"
)

announce() { printf '\n\033[1;34m▶ %s\033[0m\n' "$1"; }

announce "Target Kubernetes context: ${kube_context} (environment ${deployment_environment})"
kubectl --context "${kube_context}" cluster-info >/dev/null

announce "Building service images with the .NET SDK container support"
for service in "${services[@]}"; do
  project="${service%%:*}"
  image="${service##*:}"
  dotnet publish "${repository_root}/${project}" -c Release -r "${container_runtime_identifier}" --self-contained false -t:PublishContainer \
    -p:ContainerRegistry="${image_registry}" -p:ContainerRepository="pricing/${image}" -p:ContainerImageTag="${image_tag}" -v quiet
done

announce "Building the desk UI image"
docker build --quiet -t "pricing/web:${image_tag}" "${repository_root}/web"
if [[ -n "${image_registry}" ]]; then
  docker tag "pricing/web:${image_tag}" "${image_registry}/pricing/web:${image_tag}"
  docker push --quiet "${image_registry}/pricing/web:${image_tag}"
fi

announce "Building the optimized Keycloak image"
docker build --quiet -t "pricing/keycloak:${image_tag}" "${repository_root}/deploy/keycloak"
if [[ -n "${image_registry}" ]]; then
  docker tag "pricing/keycloak:${image_tag}" "${image_registry}/pricing/keycloak:${image_tag}"
  docker push --quiet "${image_registry}/pricing/keycloak:${image_tag}"
fi

if [[ "${kube_context}" == kind-* ]]; then
  announce "Loading images into the kind cluster"
  for service in "${services[@]}" "web:web" "keycloak:keycloak"; do
    kind load docker-image "pricing/${service##*:}:${image_tag}" --name "${kube_context#kind-}"
  done
fi

announce "Deploying operators, observability, identity and the pricing platform"
helmfile_arguments=(--environment "${deployment_environment}" --kube-context "${kube_context}" --state-values-set "imageRegistry=${cluster_image_registry}" --state-values-set "imagePullPolicy=${IMAGE_PULL_POLICY:-Never}" apply --skip-diff-on-install)
if command -v helmfile >/dev/null 2>&1; then
  (cd "${repository_root}/deploy" && helmfile "${helmfile_arguments[@]}")
else
  container_kubeconfig="$(mktemp -d)/config"
  kubectl config view --minify --flatten --context "${kube_context}" > "${container_kubeconfig}"
  original_server_host="$(kubectl config view --minify --context "${kube_context}" -o jsonpath='{.clusters[0].cluster.server}' | sed -E 's#https://([^:/]+).*#\1#')"
  if [[ "${original_server_host}" =~ ^(127\.0\.0\.1|localhost|0\.0\.0\.0)$ ]]; then
    cluster_name="$(kubectl config view --minify --context "${kube_context}" -o jsonpath='{.clusters[0].name}')"
    sed -i.bak -E "s#https://${original_server_host}#https://host.docker.internal#" "${container_kubeconfig}"
    KUBECONFIG="${container_kubeconfig}" kubectl config set-cluster "${cluster_name}" --tls-server-name="${original_server_host/0.0.0.0/host.docker.internal}" >/dev/null
  fi
  docker run --rm \
    -v "${container_kubeconfig}:/root/.kube/config:ro" \
    -v "${repository_root}/deploy:/deploy" \
    -w /deploy \
    "${helmfile_image}" \
    helmfile "${helmfile_arguments[@]}"
fi

public_host="$(awk '/^publicHost:/ {print $2}' "${repository_root}/deploy/environments/${deployment_environment}.yaml")"
grafana_password="$( (kubectl --context "${kube_context}" -n monitoring get secret grafana-admin -o jsonpath='{.data.admin-password}' 2>/dev/null || kubectl --context "${kube_context}" -n monitoring get secret kube-prometheus-stack-grafana -o jsonpath='{.data.admin-password}' 2>/dev/null) | base64 --decode)"
grafana_password="${grafana_password:-not generated yet}"
keycloak_password="$(kubectl --context "${kube_context}" -n pricing get secret pricing-platform-oidc-clients -o jsonpath='{.data.keycloak-admin}' | base64 --decode)"

announce "Pricing platform is up"
cat <<SUMMARY
  Desk UI          https://${public_host}
  Identity         https://identity.${public_host}/admin   (platform-admin / ${keycloak_password})
  Grafana          https://grafana.${public_host}          (admin / ${grafana_password})
  Trader account   trader / trader (password change required at first sign-in)
SUMMARY
