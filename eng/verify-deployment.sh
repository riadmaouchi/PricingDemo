#!/usr/bin/env bash
set -euo pipefail

repository_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
if command -v mise >/dev/null 2>&1; then eval "$(mise --cd "${repository_root}" env --shell bash)"; fi
rendered_directory="${repository_root}/.local/rendered"
kubernetes_version="1.37.0"
crd_schemas="https://raw.githubusercontent.com/datreeio/CRDs-catalog/main/{{.Group}}/{{.ResourceKind}}_{{.ResourceAPIVersion}}.json"
environments=("${@:-local workstation staging production}")
read -r -a environments <<< "${environments[*]}"
failures=0

announce() { printf '\n\033[1;34m▶ %s\033[0m\n' "$1"; }

python_with_dependencies=(uv run --quiet --no-project --python 3.14 --with pyyaml==6.0.4)

announce "Deployment checks prove they catch known deployment mistakes"
(cd "${repository_root}/eng" && "${python_with_dependencies[@]}" --with pytest==9.2.0 pytest -q -p no:cacheprovider deployment_checks_test.py platform_applications_test.py)

mkdir -p "${rendered_directory}"
for environment in "${environments[@]}"; do
  rendered="${rendered_directory}/${environment}"
  announce "Rendering ${environment}, one directory per release"
  "${repository_root}/eng/render-deployment.sh" "${environment}" "${rendered}" >/dev/null

  announce "${environment} renders the same manifests twice (no value generated at render time)"
  second_render="$(mktemp -d)"
  "${repository_root}/eng/render-deployment.sh" "${environment}" "${second_render}" >/dev/null
  if ! diff -rq "${rendered}" "${second_render}"; then
    echo "${environment}: two renders differ; generate secrets in the cluster (External Secrets), never at render time" >&2
    failures=$((failures + 1))
  fi
  rm -rf "${second_render}"

  announce "Schemas of ${environment} (kubeconform, Kubernetes ${kubernetes_version})"
  kubeconform -strict -summary -ignore-missing-schemas -ignore-filename-pattern "releases[.]json" -kubernetes-version "${kubernetes_version}" \
    -schema-location default -schema-location "${crd_schemas}" "${rendered}" || failures=$((failures + 1))

  announce "Namespaces, Pod Security, network policies and ordering of ${environment}"
  check_arguments=("${rendered}" --environment "${environment}" --releases "${rendered}/releases.json")
  if [[ "${environment}" == "local" ]]; then
    check_arguments+=(--cluster-pod-security privileged)
  else
    check_arguments+=(--delivered-by-argo-cd --namespace-created-outside argocd)
  fi
  "${python_with_dependencies[@]}" "${repository_root}/eng/deployment_checks.py" "${check_arguments[@]}" || failures=$((failures + 1))
done

if (( failures > 0 )); then
  echo "${failures} deployment check(s) failed" >&2
  exit 1
fi
