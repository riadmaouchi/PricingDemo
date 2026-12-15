#!/usr/bin/env bash
set -euo pipefail

repository_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
eval "$(mise --cd "${repository_root}" env --shell bash)"
state_directory="${repository_root}/.local"
cluster_api_directory="${repository_root}/deploy/cluster-api"
management_kubeconfig="${state_directory}/management.kubeconfig"
workload_kubeconfig="${state_directory}/pricing.kubeconfig"
registry_name="pricing-registry"
registry_host_port="${PRICING_REGISTRY_PORT:-5101}"
registry_image="registry:3"
artifact_tag="local"
image_tags_file="${state_directory}/image-tags.yaml"
delivery="${PRICING_DELIVERY:-create}"
public_https_port="8443"
native_sdk_image="mcr.microsoft.com/dotnet/sdk:11.0.101-resolute-aot@sha256:a0a791b4c4c8256cd3dcb83006c110222cfdd806fbce556604ccf8da02b24bff"
container_runtime_identifier="linux-$( [[ "$(uname -m)" == "arm64" || "$(uname -m)" == "aarch64" ]] && echo arm64 || echo x64 )"
services=(
  "src/Instruments/Instruments.Api:instruments-api"
  "src/PricingParameters/PricingParameters.Api:pricing-parameters-api"
  "src/Positions/Positions.Api:positions-api"
  "src/RequestHistory/RequestHistory.Api:request-history-api"
  "src/MarketData/MarketData.Feeder:market-data-feeder"
  "src/Pricing/Pricing.Silo:pricing-silo"
  "src/Gateway/Gateway:gateway"
)

stage_timings="${state_directory}/delivery-timings"
current_stage=""
current_stage_started=0
close_current_stage() {
  if [[ -n "${current_stage}" ]]; then
    printf '%5ds  %s\n' "$((SECONDS - current_stage_started))" "${current_stage}" >> "${stage_timings}"
  fi
}
announce() {
  close_current_stage
  current_stage="$1"
  current_stage_started=${SECONDS}
  printf '\n\033[1;34m▶ %s\033[0m\n' "$1"
}
print_stage_timings() {
  close_current_stage
  current_stage=""
  printf '\n\033[1;34m▶ Duration of each stage (%ds in total)\033[0m\n' "${SECONDS}"
  cat "${stage_timings}"
}
mkdir -p "${state_directory}"
delivered_commit="$(git -C "${repository_root}" rev-parse --short=12 HEAD 2>/dev/null || true)"
if [[ -z "${delivered_commit}" ]]; then
  echo "No git commit to deliver: commit the working tree first." >&2
  exit 1
fi
uncommitted_changes="$(git -C "${repository_root}" status --porcelain | wc -l | tr -d ' ')"
if (( uncommitted_changes > 0 )); then
  if [[ "${PRICING_ALLOW_UNCOMMITTED:-}" != "1" ]]; then
    echo "The working tree has ${uncommitted_changes} uncommitted change(s). A delivery builds its images from the working tree, so it would ship code no commit describes." >&2
    echo "Commit first, or deliver anyway with PRICING_ALLOW_UNCOMMITTED=1." >&2
    git -C "${repository_root}" status --short | head -20 >&2
    exit 1
  fi
  delivered_commit="${delivered_commit}-uncommitted"
fi
echo "${delivered_commit}" > "${state_directory}/delivered-commit"
delivery_lock="${state_directory}/delivery.lock"
if ! mkdir "${delivery_lock}" 2>/dev/null; then
  holder="$(cat "${delivery_lock}/pid" 2>/dev/null || true)"
  if [[ -n "${holder}" ]] && kill -0 "${holder}" 2>/dev/null; then
    echo "Another delivery (process ${holder}) is still running: wait for it, its stages are in ${state_directory}/delivery-timings" >&2
    exit 1
  fi
  rm -rf "${delivery_lock}"
  mkdir "${delivery_lock}"
fi
echo $$ > "${delivery_lock}/pid"
: > "${stage_timings}"
trap 'print_stage_timings; rm -rf "${delivery_lock}"' EXIT

podman_machine="${PRICING_PODMAN_MACHINE:-pricing}"
mkdir -p "${state_directory}"

required_free_gigabytes="${PRICING_REQUIRED_FREE_GIGABYTES:-35}"
available_gigabytes="$(df -Pk "${HOME}" | awk 'NR == 2 {print int($4 / 1048576)}')"
podman_machine_exists() { podman machine list --format '{{.Name}}' | sed 's/\*$//' | grep -qx "${podman_machine}"; }
if ! podman_machine_exists && (( available_gigabytes < required_free_gigabytes )); then
  echo "only ${available_gigabytes} GiB free on the disk, the platform needs ${required_free_gigabytes} GiB: free some space first" >&2
  exit 1
fi

announce "Podman machine ${podman_machine} (rootful, dedicated to the platform)"
if [[ "${delivery}" == "update" ]] && ! podman_machine_exists; then
  echo "No Podman machine ${podman_machine} yet: create the platform first with mise run platform:create" >&2
  exit 1
fi
if ! podman_machine_exists; then
  podman machine init "${podman_machine}" --rootful --cpus 8 --memory "${PRICING_MACHINE_MEMORY_MB:-12288}" --disk-size 60 --now
elif [[ "$(podman machine inspect "${podman_machine}" --format '{{.State}}')" != "running" ]]; then
  podman machine start "${podman_machine}"
fi
podman system connection default "${podman_machine}-root"
node "${repository_root}/eng/workstationClock.ts"
node_addresses_file="${state_directory}/node-addresses"

record_node_addresses() { node "${repository_root}/eng/workstationNodes.ts" record "$1"; }
restart_stopped_nodes_on_their_addresses() { node "${repository_root}/eng/workstationNodes.ts" restart "$1"; }

if [[ -n "$(podman ps -a --filter label=io.x-k8s.kind.cluster=pricing --filter status=exited --format '{{.Names}}')" ]]; then
  announce "Restarting the cluster nodes stopped with the machine, on the addresses their certificates name"
  restart_stopped_nodes_on_their_addresses "${node_addresses_file}"
fi
export KIND_EXPERIMENTAL_PROVIDER=podman

cluster_api_provider_namespaces=(capi-system capi-kubeadm-bootstrap-system capi-kubeadm-control-plane-system capd-system caaph-system)

tolerate_a_busy_workstation() {
  local namespace deployment arguments
  for namespace in "${cluster_api_provider_namespaces[@]}"; do
    for deployment in $(kubectl -n "${namespace}" get deployment -o name); do
      arguments="$(kubectl -n "${namespace}" get "${deployment}" -o jsonpath='{.spec.template.spec.containers[0].args}')"
      if [[ "${arguments}" == *"--leader-elect-lease-duration"* ]]; then
        continue
      fi
      kubectl -n "${namespace}" patch "${deployment}" --type json -p '[
        {"op": "add", "path": "/spec/template/spec/containers/0/args/-", "value": "--leader-elect-lease-duration=60s"},
        {"op": "add", "path": "/spec/template/spec/containers/0/args/-", "value": "--leader-elect-renew-deadline=45s"},
        {"op": "add", "path": "/spec/template/spec/containers/0/args/-", "value": "--leader-elect-retry-period=10s"},
        {"op": "replace", "path": "/spec/template/spec/containers/0/livenessProbe/timeoutSeconds", "value": 5},
        {"op": "replace", "path": "/spec/template/spec/containers/0/livenessProbe/failureThreshold", "value": 6}
      ]' >/dev/null
    done
  done
}

install_cluster_api_providers() {
  if ! kubectl get namespace capd-system >/dev/null 2>&1; then
    kubectl create namespace capd-system >/dev/null
    kubectl label namespace capd-system pod-security.kubernetes.io/enforce=privileged --overwrite >/dev/null
    CLUSTER_TOPOLOGY=true EXP_CLUSTER_RESOURCE_SET=true clusterctl init --infrastructure docker --addon helm --wait-providers
  fi
  tolerate_a_busy_workstation
}

wait_for_cluster_api_controllers() {
  local namespace
  for namespace in "${cluster_api_provider_namespaces[@]}"; do
    kubectl -n "${namespace}" wait deployment --all --for=condition=Available --timeout=600s >/dev/null
  done
}

apply_cluster_definition() {
  local attempt
  for attempt in 1 2 3 4 5; do
    if kubectl apply --server-side "$@" >/dev/null; then
      return 0
    fi
    echo "Cluster API webhooks not answering yet (attempt ${attempt}), waiting for the controllers" >&2
    wait_for_cluster_api_controllers
    sleep 10
  done
  return 1
}

workstation_releases() {
  local monitoring_override=()
  if [[ "$(cat "${state_directory}/monitoring" 2>/dev/null)" == "on" ]]; then monitoring_override=(--state-values-set "components.monitoring=true"); fi
  if [[ "$(cat "${state_directory}/profiling" 2>/dev/null)" == "on" ]]; then monitoring_override+=(--state-values-set "components.profiling=true"); fi
  (cd "${repository_root}/deploy" && helmfile --environment workstation ${monitoring_override[@]+"${monitoring_override[@]}"} list --output json)
}

declare_workload_cluster() {
  wait_for_cluster_api_controllers
  local cluster_exists=false
  if kubectl -n pricing-clusters get cluster pricing >/dev/null 2>&1; then
    cluster_exists=true
    echo "Cluster 'pricing' already exists: changes of the ClusterClass and of its variables (control plane settings) apply when the cluster is created again, or through mise run platform:resize"
  else
    apply_cluster_definition -f "${cluster_api_directory}/cluster-class.yaml"
  fi
  kubectl -n pricing-clusters create configmap local-path-storage --from-file=local-path-storage.yaml="${cluster_api_directory}/local-path-storage.yaml" --dry-run=client -o yaml > "${state_directory}/local-path-storage-configmap.yaml"
  apply_cluster_definition -f "${state_directory}/local-path-storage-configmap.yaml"
  apply_cluster_definition -f "${cluster_api_directory}/cluster-addons.yaml"
  declare_platform_applications
  if [[ "${cluster_exists}" == "false" ]]; then
    apply_cluster_definition -f "${cluster_api_directory}/pricing-cluster.yaml"
  fi
}

declare_platform_applications() {
  local releases platform_applications
  releases="$(mktemp)"
  platform_applications="$(mktemp)"
  workstation_releases > "${releases}"
  uv run --quiet --no-project --python 3.14 --with pyyaml==6.0.4 "${repository_root}/eng/platform_applications.py" "${releases}" \
    --repository oci://pricing-registry:5000/pricing/platform-deployment --revision "${artifact_tag}" > "${platform_applications}"
  uv run --quiet --no-project --python 3.14 --with pyyaml==6.0.4 python - "${cluster_api_directory}/continuous-delivery.yaml" "${repository_root}/deploy/argocd/argo-cd-values.yaml" "${platform_applications}" "${repository_root}/deploy/argocd/argo-cd-workstation.yaml" <<'PYTHON' > "${state_directory}/continuous-delivery.yaml"
import sys, yaml
manifests = list(yaml.safe_load_all(open(sys.argv[1])))
values = yaml.safe_load(open(sys.argv[2]))


def merge_into(target, overrides):
    for key, value in overrides.items():
        if isinstance(value, dict) and isinstance(target.get(key), dict):
            merge_into(target[key], value)
        else:
            target[key] = value


merge_into(values, yaml.safe_load(open(sys.argv[4])))
platform_applications = open(sys.argv[3]).read()
values["configs"]["params"]["controller.repo.server.timeout.seconds"] = "600"
values["configs"]["cm"]["timeout.reconciliation"] = "600s"
values["configs"]["repositories"] = {
    "pricing-platform-deployment": {
        "url": "oci://pricing-registry:5000/pricing/platform-deployment",
        "type": "oci",
        "name": "pricing-platform-deployment",
        "insecureOCIForceHttp": "true",
    }
}
values["configs"].pop("cmp", None)
values["repoServer"].pop("extraContainers", None)
values["repoServer"].pop("volumes", None)
for manifest in manifests:
    if manifest["spec"]["valuesTemplate"] == "ARGO_CD_VALUES":
        manifest["spec"]["valuesTemplate"] = yaml.safe_dump(values, sort_keys=False)
    if manifest["spec"]["valuesTemplate"] == "PLATFORM_APPLICATIONS":
        manifest["spec"]["valuesTemplate"] = platform_applications
print(yaml.safe_dump_all(manifests, sort_keys=False))
PYTHON
  apply_cluster_definition -f "${state_directory}/continuous-delivery.yaml"
  rm -f "${releases}" "${platform_applications}"
}

workload_cluster_manages_itself() {
  [[ -s "${workload_kubeconfig}" ]] && KUBECONFIG="${workload_kubeconfig}" kubectl get namespace capd-system --request-timeout=10s >/dev/null 2>&1
}

workload_cluster_nodes_exist() {
  [[ -n "$(podman ps -a --filter label=io.x-k8s.kind.cluster=pricing --format '{{.Names}}')" ]]
}

wait_for_existing_workload_cluster() {
  local attempt
  for attempt in $(seq 1 60); do
    KUBECONFIG="${workload_kubeconfig}" kubectl get --raw /readyz --request-timeout=10s >/dev/null 2>&1 && return 0
    sleep 10
  done
  echo "The nodes of cluster 'pricing' exist but its API server never became ready: read 'podman logs' of the control plane before recreating anything" >&2
  exit 1
}

if workload_cluster_nodes_exist && [[ -s "${workload_kubeconfig}" ]]; then
  wait_for_existing_workload_cluster
fi

if [[ "${delivery}" == "update" ]]; then
  if ! workload_cluster_manages_itself; then
    echo "Cluster 'pricing' is not running: start it with mise run platform:start, or create it with mise run platform:create" >&2
    exit 1
  fi
  export KUBECONFIG="${workload_kubeconfig}"
elif workload_cluster_manages_itself; then
  announce "Workload cluster 'pricing' already manages itself through Cluster API"
  export KUBECONFIG="${workload_kubeconfig}"
  tolerate_a_busy_workstation
  declare_workload_cluster
else
  announce "Temporary management cluster (kind) with the Cluster API Docker and Helm providers"
  if ! kind get clusters 2>/dev/null | grep -qx pricing-management; then
    kind create cluster --config "${cluster_api_directory}/management-cluster.yaml" --kubeconfig "${management_kubeconfig}"
  fi
  kind get kubeconfig --name pricing-management > "${management_kubeconfig}"
  export KUBECONFIG="${management_kubeconfig}"
  kubectl wait --for=condition=Ready node --all --timeout=300s >/dev/null
  install_cluster_api_providers
fi

announce "Local OCI registry ${registry_name} for images and the deployment artifact"
podman network exists kind || podman network create kind >/dev/null
registry_allows_deletions() {
  podman inspect "${registry_name}" --format '{{range .Config.Env}}{{println .}}{{end}}' | grep -q '^REGISTRY_STORAGE_DELETE_ENABLED=true$'
}
if podman container exists "${registry_name}" \
  && { [[ "$(podman port "${registry_name}" 5000/tcp 2>/dev/null)" != "127.0.0.1:${registry_host_port}" ]] || ! registry_allows_deletions; }; then
  podman rm --force "${registry_name}" >/dev/null
fi
if ! podman container exists "${registry_name}"; then
  if lsof -nP -iTCP:"${registry_host_port}" -sTCP:LISTEN >/dev/null 2>&1; then
    echo "port ${registry_host_port} is already used by another process; set PRICING_REGISTRY_PORT to a free port" >&2
    exit 1
  fi
  podman run -d --restart=always --name "${registry_name}" --network kind -p "127.0.0.1:${registry_host_port}:5000" \
    -e REGISTRY_STORAGE_DELETE_ENABLED=true -v pricing-registry-data:/var/lib/registry "docker.io/library/${registry_image}" >/dev/null
fi
podman start "${registry_name}" >/dev/null

minimum_free_gigabytes="${PRICING_MINIMUM_FREE_GIGABYTES:-15}"
free_gigabytes() { df -k "${repository_root}" | awk 'NR == 2 { print int($4 / 1048576) }'; }
if (( $(free_gigabytes) < minimum_free_gigabytes )); then
  announce "Less than ${minimum_free_gigabytes} GB free on the workstation: cleaning before building images"
  "${repository_root}/eng/clean-workstation.sh" || echo "cleaning did not finish; checking the free space anyway" >&2
  if (( $(free_gigabytes) < minimum_free_gigabytes )); then
    echo "Only $(free_gigabytes) GB free after cleaning; building images needs ${minimum_free_gigabytes} GB. Free space on macOS (IDE, Homebrew, npm caches) and run again." >&2
    exit 1
  fi
fi

announce "Images built from their content, only when the registry does not already have them"
image_fingerprints="$(python3 -I "${repository_root}/eng/image_fingerprints.py" "${repository_root}" "${container_runtime_identifier}")"
manifest_media_types="application/vnd.oci.image.index.v1+json,application/vnd.oci.image.manifest.v1+json,application/vnd.docker.distribution.manifest.list.v2+json,application/vnd.docker.distribution.manifest.v2+json"
registry_has() { curl -fs -o /dev/null -H "Accept: ${manifest_media_types}" "http://localhost:${registry_host_port}/v2/pricing/$1/manifests/$2"; }
images_to_build=""
profiling_choice="$(cat "${repository_root}/.local/profiling" 2>/dev/null || echo off)"
while read -r repository values_key tag; do
  if [[ "${repository}" == "dotnet-profiler" && "${profiling_choice}" != "on" ]]; then
    continue
  elif registry_has "${repository}" "${tag}"; then
    echo "${repository}:${tag} already built"
  else
    images_to_build="${images_to_build} ${repository}:${tag}"
  fi
done <<<"${image_fingerprints}"
tag_of() { awk -v repository="$1" '$1 == repository { print $3 }' <<<"${image_fingerprints}"; }
needs_build() { [[ " ${images_to_build} " == *" $1:"* ]]; }
dotnet_images_to_build=0
for service in "${services[@]}"; do
  if needs_build "${service##*:}"; then dotnet_images_to_build=$((dotnet_images_to_build + 1)); fi
done

running_nodes=""
minimum_machine_megabytes_to_build="${PRICING_MINIMUM_MACHINE_MEGABYTES_TO_BUILD:-3500}"
available_machine_megabytes="$(podman machine ssh "${podman_machine}" free -m 2>/dev/null | awk '/^Mem:/ { print $7 }')"
if (( dotnet_images_to_build > 0 )) && (( ${available_machine_megabytes:-0} < minimum_machine_megabytes_to_build )); then
  running_nodes="$(podman ps --filter label=io.x-k8s.kind.cluster=pricing --format '{{.Names}}')"
  if [[ -n "${running_nodes}" ]]; then
    announce "Cluster nodes paused while ${dotnet_images_to_build} .NET images build: only ${available_machine_megabytes} MB free in the machine"
    record_node_addresses "${node_addresses_file}"
    podman stop --time 30 ${running_nodes} >/dev/null
  fi
fi

if [[ -n "${images_to_build}" ]]; then
  announce "Building${images_to_build}"
fi
publish_native_image() {
  local project="$1" repository="$2" tag="$3" archive_directory
  archive_directory="$(mktemp -d "${repository_root}/.local/native-image.XXXXXX")"
  podman run --rm -v "${repository_root}:/repository:ro" -v pricing-nuget-cache:/root/.nuget/packages -v "${archive_directory}:/images" "${native_sdk_image}" bash -c "
    set -euo pipefail
    mkdir /work && cd /repository
    tar --exclude=./web/node_modules --exclude='*/bin' --exclude='*/obj' --exclude=./.local --exclude=./.git -cf - . | tar -xf - -C /work
    cd /work && dotnet publish ${project} -c Release -r ${container_runtime_identifier} -t:PublishContainer -p:OpenApiGenerateDocuments=false \
      -p:ContainerArchiveOutputPath=/images/${repository}.tar -p:ContainerRepository=pricing/${repository} -p:ContainerImageTag=${tag} -v quiet" >/dev/null
  podman load --quiet --input "${archive_directory}/${repository}.tar" >/dev/null
  podman tag "pricing/${repository}:${tag}" "localhost:${registry_host_port}/pricing/${repository}:${tag}"
  podman push --quiet --tls-verify=false "localhost:${registry_host_port}/pricing/${repository}:${tag}" >/dev/null
  podman rmi --force "pricing/${repository}:${tag}" "localhost:${registry_host_port}/pricing/${repository}:${tag}" >/dev/null 2>&1 || true
  rm -rf "${archive_directory}"
}

for service in "${services[@]}"; do
  repository="${service##*:}"
  needs_build "${repository}" || continue
  if grep -q "<PublishAot>true</PublishAot>" "${repository_root}/${service%%:*}/"*.csproj; then
    publish_native_image "${service%%:*}" "${repository}" "$(tag_of "${repository}")"
    continue
  fi
  dotnet publish "${repository_root}/${service%%:*}" -c Release -r "${container_runtime_identifier}" --self-contained false -t:PublishContainer \
    -p:ContainerRegistry="localhost:${registry_host_port}" -p:ContainerRepository="pricing/${repository}" -p:ContainerImageTag="$(tag_of "${repository}")" \
    -p:OpenApiGenerateDocuments=false -v quiet
done
if needs_build web; then
  (cd "${repository_root}/web" && npm ci --ignore-scripts --engine-strict --no-audit --no-fund >/dev/null && npm run build >/dev/null)
  podman build --quiet --target desk-built-on-the-workstation --ignorefile "${repository_root}/web/workstation.dockerignore" -t "localhost:${registry_host_port}/pricing/web:$(tag_of web)" "${repository_root}/web" >/dev/null
  podman push --quiet --tls-verify=false "localhost:${registry_host_port}/pricing/web:$(tag_of web)" >/dev/null
fi
if needs_build dotnet-profiler; then
  podman build --quiet -t "localhost:${registry_host_port}/pricing/dotnet-profiler:$(tag_of dotnet-profiler)" "${repository_root}/deploy/profiling" >/dev/null
  podman push --quiet --tls-verify=false "localhost:${registry_host_port}/pricing/dotnet-profiler:$(tag_of dotnet-profiler)" >/dev/null
fi
if needs_build keycloak; then
  podman build --quiet -t "localhost:${registry_host_port}/pricing/keycloak:$(tag_of keycloak)" "${repository_root}/deploy/keycloak" >/dev/null
  podman push --quiet --tls-verify=false "localhost:${registry_host_port}/pricing/keycloak:$(tag_of keycloak)" >/dev/null
fi
if [[ -s "${image_tags_file}" ]]; then cp "${image_tags_file}" "${image_tags_file%.yaml}.previous.yaml"; fi
{
  echo "imageTags:"
  while read -r repository values_key tag; do echo "  ${values_key}: ${tag}"; done <<<"${image_fingerprints}"
} > "${image_tags_file}"
if [[ -n "${running_nodes}" ]]; then
  announce "Cluster nodes restarted on their recorded addresses"
  restart_stopped_nodes_on_their_addresses "${node_addresses_file}"
  wait_for_existing_workload_cluster
fi

announce "Rendered manifests of every release published as an OCI artifact for Argo CD"
rendered_directory="$(PRICING_IMAGE_TAGS_FILE="${image_tags_file}" node "${repository_root}/eng/renderDeploymentCommand.ts" workstation)"
artifact_directory="$(mktemp -d)"
COPYFILE_DISABLE=1 tar --exclude '._*' --exclude '.DS_Store' -czf "${artifact_directory}/platform-deployment.tar.gz" -C "${rendered_directory}" .
(cd "${artifact_directory}" && oras push --plain-http "localhost:${registry_host_port}/pricing/platform-deployment:${artifact_tag}" \
  --artifact-type application/vnd.pricing.platform.deployment --annotation "org.opencontainers.image.revision=${delivered_commit}" \
  "platform-deployment.tar.gz:application/vnd.oci.image.layer.v1.tar+gzip" >/dev/null)
rm -rf "${artifact_directory}"
published_revision="$(oras resolve --plain-http "localhost:${registry_host_port}/pricing/platform-deployment:${artifact_tag}")"

if [[ "${delivery}" == "update" ]]; then
  announce "Argo CD applications declared for the releases installed now (monitoring $(cat "${state_directory}/monitoring" 2>/dev/null || echo off), profiling $(cat "${state_directory}/profiling" 2>/dev/null || echo off))"
  declare_platform_applications
fi


if ! workload_cluster_manages_itself; then
  announce "Workload cluster 'pricing' declared through a ClusterClass"
  declare_workload_cluster
  kubectl -n pricing-clusters wait cluster/pricing --for=condition=ControlPlaneAvailable --timeout=900s >/dev/null
  clusterctl get kubeconfig pricing --namespace pricing-clusters > "${workload_kubeconfig}"
  if [[ "$(uname -s)" == "Darwin" ]]; then
    load_balancer_port="$(podman port pricing-lb 6443/tcp | head -1 | sed 's/.*://')"
    KUBECONFIG="${workload_kubeconfig}" kubectl config set-cluster pricing --server="https://127.0.0.1:${load_balancer_port}" >/dev/null
  fi
  KUBECONFIG="${workload_kubeconfig}" kubectl wait --for=condition=Ready node --all --timeout=900s >/dev/null

  announce "Pivot: the workload cluster takes over its own Cluster API management"
  KUBECONFIG="${workload_kubeconfig}" install_cluster_api_providers
  clusterctl move --namespace pricing-clusters --to-kubeconfig "${workload_kubeconfig}"
  KUBECONFIG="${workload_kubeconfig}" declare_workload_cluster
  kind delete cluster --name pricing-management
  rm -f "${management_kubeconfig}"
fi
export KUBECONFIG="${workload_kubeconfig}"
KUBECONFIG="${workload_kubeconfig}" kubectl -n pricing-clusters wait cluster/pricing --for=condition=Available --timeout=900s >/dev/null


announce "Argo CD reconciles one application per Helmfile release"
export KUBECONFIG="${workload_kubeconfig}"
record_node_addresses "${node_addresses_file}"
until kubectl -n argocd get applications.argoproj.io --no-headers 2>/dev/null | grep -q .; do sleep 5; done
kubectl -n argocd rollout status statefulset/argo-cd-argocd-application-controller --timeout=600s >/dev/null
kubectl -n argocd rollout status deployment/argo-cd-argocd-repo-server --timeout=600s >/dev/null

refresh_every_application() {
  for application in $(kubectl -n argocd get applications.argoproj.io -o name); do
    kubectl -n argocd annotate "${application}" argocd.argoproj.io/refresh=hard --overwrite >/dev/null
  done
}

retry_failed_synchronisations() {
  for application in $(kubectl -n argocd get applications.argoproj.io -o name); do
    if [[ "$(kubectl -n argocd get "${application}" -o jsonpath='{.status.operationState.phase}')" =~ ^(Failed|Error)$ ]]; then
      kubectl -n argocd patch "${application}" --type merge \
        -p '{"operation":{"initiatedBy":{"username":"workstation-delivery"},"sync":{"syncStrategy":{"hook":{}}}}}' >/dev/null
    fi
  done
}

synchronise_out_of_sync_applications() {
  local application
  while read -r application sync_status operation_phase; do
    if [[ "${sync_status}" == "OutOfSync" && "${operation_phase}" != "Running" ]]; then
      kubectl -n argocd patch "application/${application}" --type merge \
        -p '{"operation":{"initiatedBy":{"username":"workstation-delivery"},"sync":{"syncStrategy":{"hook":{}}}}}' >/dev/null 2>&1 || true
    fi
  done < <(kubectl -n argocd get applications.argoproj.io -o jsonpath='{range .items[*]}{.metadata.name}{" "}{.status.sync.status}{" "}{.status.operationState.phase}{"\n"}{end}')
}

terminate_operations_on_the_previous_artifact() {
  for application in $(kubectl -n argocd get applications.argoproj.io -o name); do
    if [[ "$(kubectl -n argocd get "${application}" -o jsonpath='{.status.operationState.phase}')" == "Running" ]]; then
      kubectl -n argocd patch "${application}" --type merge -p '{"status":{"operationState":{"phase":"Terminating"}}}' >/dev/null
    fi
  done
}

expected_images="$(while read -r repository values_key tag; do echo "pricing/${repository}:${tag}"; done <<<"${image_fingerprints}")"
services_declared_on_the_built_tag() {
  local images
  images="$(kubectl -n pricing get deployments -l app.kubernetes.io/part-of=pricing-platform -o jsonpath='{range .items[*]}{.spec.template.spec.containers[0].image}{"\n"}{end}' 2>/dev/null | grep -- "/pricing/" | sed 's#^.*/pricing/#pricing/#' || true)"
  [[ -n "${images}" ]] && ! grep -vxF -f <(echo "${expected_images}") <<<"${images}" | grep -q .
}

every_application_synced_on_the_published_revision() {
  ! kubectl -n argocd get applications.argoproj.io -o jsonpath='{range .items[*]}{.status.sync.revision}{" "}{.status.sync.status}{"\n"}{end}' \
    | grep -vx "${published_revision} Synced" | grep -q .
}

delivered() { services_declared_on_the_built_tag && every_application_synced_on_the_published_revision; }

terminate_operations_on_the_previous_artifact
refresh_every_application
for attempt in $(seq 1 120); do
  delivered && break
  synchronise_out_of_sync_applications
  if (( attempt % 12 == 0 )); then retry_failed_synchronisations; fi
  if (( attempt % 24 == 0 )); then refresh_every_application; fi
  sleep 5
done
delivered || { echo "Argo CD did not deliver revision ${published_revision} with the built images" >&2; exit 1; }
node "${repository_root}/eng/followPlatformDeliveryCommand.ts" "${PRICING_DELIVERY_TIMEOUT_MINUTES:-30}"

announce "Workstation cleaned now that the built images are delivered"
"${repository_root}/eng/clean-workstation.sh" || echo "Cleaning failed; run mise run workstation:clean" >&2

node "${repository_root}/eng/openWorkstationPlatformCommand.ts"
