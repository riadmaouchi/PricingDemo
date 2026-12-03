#!/usr/bin/env bash
set -euo pipefail

repository_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
if command -v mise >/dev/null 2>&1; then eval "$(mise --cd "${repository_root}" env --shell bash)"; fi
environment="${1:?usage: $0 <environment> [output directory]}"
output_directory="${2:-${repository_root}/.local/rendered/${environment}}"

rm -rf "${output_directory}"
mkdir -p "${output_directory}"
cd "${repository_root}/deploy"
image_tag_override=()
if [[ -n "${PRICING_IMAGE_TAG:-}" ]]; then image_tag_override=(--state-values-set "imageTag=${PRICING_IMAGE_TAG}"); fi
if [[ -n "${PRICING_IMAGE_TAGS_FILE:-}" ]]; then image_tag_override+=(--state-values-file "${PRICING_IMAGE_TAGS_FILE}"); fi
monitoring_choice_file="${repository_root}/.local/monitoring"
if [[ "${environment}" == "workstation" && "$(cat "${monitoring_choice_file}" 2>/dev/null)" == "on" ]]; then
  image_tag_override+=(--state-values-set "components.monitoring=true")
fi
if [[ "${environment}" == "workstation" && "$(cat "${repository_root}/.local/profiling" 2>/dev/null)" == "on" ]]; then
  image_tag_override+=(--state-values-set "components.profiling=true")
fi
helmfile --environment "${environment}" ${image_tag_override[@]+"${image_tag_override[@]}"} list --output json > "${output_directory}/releases.json"
helmfile --environment "${environment}" ${image_tag_override[@]+"${image_tag_override[@]}"} --quiet template --include-crds \
  --output-dir "${output_directory}" \
  --output-dir-template '{{ .OutputDir }}/{{ .Release.Name }}' \
  --args "--api-versions monitoring.coreos.com/v1 --api-versions gateway.networking.k8s.io/v1 --api-versions postgresql.cnpg.io/v1 --api-versions external-secrets.io/v1" >/dev/null
find "${output_directory}" -name '._*' -delete
if [[ -d "${output_directory}/chaos-mesh" ]]; then
  find "${output_directory}/chaos-mesh" -name '*.yaml' -exec sed -i.bak -E 's/^([[:space:]]*rollme: ).*$/\1"certificates-issued-by-cert-manager"/' {} +
  find "${output_directory}/chaos-mesh" -name '*.yaml.bak' -delete
fi
echo "${output_directory}"
