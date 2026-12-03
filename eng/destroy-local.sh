#!/usr/bin/env bash
set -euo pipefail

repository_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
kube_context="${KUBE_CONTEXT:-$(kubectl config current-context)}"
deployment_environment="${PRICING_ENVIRONMENT:-local}"

if command -v helmfile >/dev/null 2>&1; then
  (cd "${repository_root}/deploy" && helmfile --environment "${deployment_environment}" --kube-context "${kube_context}" destroy)
else
  docker run --rm -v "${HOME}/.kube:/root/.kube:ro" -v "${repository_root}/deploy:/deploy" -w /deploy \
    ghcr.io/helmfile/helmfile:v1.8.5 helmfile --environment "${deployment_environment}" --kube-context "${kube_context}" destroy
fi
kubectl --context "${kube_context}" delete namespace pricing monitoring --ignore-not-found
