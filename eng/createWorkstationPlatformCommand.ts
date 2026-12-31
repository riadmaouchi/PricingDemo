import { appendFileSync, copyFileSync, existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, statSync, writeFileSync } from "node:fs";
import { arch, homedir } from "node:os";
import { join } from "node:path";
import { cleanWorkstation, freeGigabytes } from "./cleanWorkstationCommand.ts";
import { releaseListArguments } from "./deploymentRender.ts";
import { announce, linesOf, output, outputOrNothing, pause, quietly, repositoryRoot, run, stateDirectory, succeeds } from "./externalCommands.ts";
import { followPlatformDelivery } from "./followPlatformDeliveryCommand.ts";
import { dotnetImages, imageFingerprints } from "./imageFingerprints.ts";
import { openWorkstationPlatform } from "./openWorkstationPlatformCommand.ts";
import { recoverGatewayAddress } from "./recoverGatewayAddressCommand.ts";
import { continuousDeliveryManifests, type HelmfileRelease } from "./platformApplications.ts";
import { renderDeployment } from "./renderDeploymentCommand.ts";
import { manifestMediaTypes } from "./workstationCleaning.ts";
import { verifyDelivery } from "./verifyDeliveryCommand.ts";
import { syncWorkstationClock } from "./workstationClock.ts";
import { availableMachineMegabytes, freeGigabytesUnder, machineExists, podmanMachine, useTheMachine, workstationHost } from "./workstationHostCommands.ts";
import {
  type ApplicationState,
  applicationsToSynchronise,
  applicationsWithFailedSynchronisation,
  everyApplicationSyncedOn,
  forcedSynchronisation,
  imagesToBuild,
  imageTagsYaml,
  isNativeAot,
  runningOperations,
  runtimeIdentifierOf,
  servicesDeclaredOnTheBuiltTags,
  stageTimingLine,
} from "./workstationDelivery.ts";
import { clusterNodes, nodeAddressesFile, recordNodeAddresses, restartStoppedNodesOnTheirAddresses } from "./workstationNodes.ts";

const clusterApiDirectory = join(repositoryRoot, "deploy", "cluster-api");
const managementKubeconfig = join(stateDirectory, "management.kubeconfig");
const workloadKubeconfig = join(stateDirectory, "pricing.kubeconfig");
const registryName = "pricing-registry";
const registryHostPort = process.env.PRICING_REGISTRY_PORT ?? "5101";
const registryImage = "registry:3";
const artifactTag = "local";
const deploymentRepository = "oci://pricing-registry:5000/pricing/platform-deployment";
const imageTagsFile = join(stateDirectory, "image-tags.yaml");
const nativeSdkImage = "mcr.microsoft.com/dotnet/sdk:11.0.101-resolute-aot@sha256:a0a791b4c4c8256cd3dcb83006c110222cfdd806fbce556604ccf8da02b24bff";
const runtimeIdentifier = runtimeIdentifierOf(arch());
const clusterApiProviderNamespaces = ["capi-system", "capi-kubeadm-bootstrap-system", "capi-kubeadm-control-plane-system", "capd-system", "caaph-system"];
const stageTimings = join(stateDirectory, "delivery-timings");
const deliveryLock = join(stateDirectory, "delivery.lock");

const started = Date.now();
let currentStage = "";
let currentStageStarted = 0;
function closeCurrentStage(): void {
  if (currentStage) {
    appendFileSync(stageTimings, stageTimingLine((Date.now() - currentStageStarted) / 1000, currentStage));
  }
}
function stage(name: string): void {
  closeCurrentStage();
  currentStage = name;
  currentStageStarted = Date.now();
  announce(name);
}
function printStageTimings(): void {
  closeCurrentStage();
  currentStage = "";
  announce(`Duration of each stage (${Math.round((Date.now() - started) / 1000)}s in total)`);
  if (existsSync(stageTimings)) {
    process.stdout.write(readFileSync(stageTimings, "utf8"));
  }
}

const choiceOf = (name: string) => (existsSync(join(stateDirectory, name)) ? readFileSync(join(stateDirectory, name), "utf8").trim() : "");
const kubectl = (...args: string[]) => output("kubectl", args);
const kubectlOrNothing = (...args: string[]) => outputOrNothing("kubectl", args);

function deliveredCommit(): string {
  const commit = outputOrNothing("git", ["-C", repositoryRoot, "rev-parse", "--short=12", "HEAD"]);
  if (!commit) {
    throw new Error("No git commit to deliver: commit the working tree first.");
  }
  const changes = linesOf(outputOrNothing("git", ["-C", repositoryRoot, "status", "--porcelain"]));
  if (changes.length === 0) {
    return commit;
  }
  if (process.env.PRICING_ALLOW_UNCOMMITTED !== "1") {
    throw new Error(
      `The working tree has ${changes.length} uncommitted change(s). A delivery builds its images from the working tree, so it would ship code no commit describes.\nCommit first, or deliver anyway with PRICING_ALLOW_UNCOMMITTED=1.\n${changes.slice(0, 20).join("\n")}`,
    );
  }
  return `${commit}-uncommitted`;
}

function takeDeliveryLock(): void {
  try {
    mkdirSync(deliveryLock);
  } catch {
    const holder = existsSync(join(deliveryLock, "pid")) ? readFileSync(join(deliveryLock, "pid"), "utf8").trim() : "";
    if (holder && succeeds("kill", ["-0", holder])) {
      throw new Error(`Another delivery (process ${holder}) is still running: wait for it, its stages are in ${stageTimings}`);
    }
    rmSync(deliveryLock, { recursive: true, force: true });
    mkdirSync(deliveryLock);
  }
  writeFileSync(join(deliveryLock, "pid"), `${process.pid}`);
}

function tolerateABusyWorkstation(): void {
  for (const namespace of clusterApiProviderNamespaces) {
    for (const deployment of linesOf(kubectlOrNothing("-n", namespace, "get", "deployment", "-o", "name"))) {
      if (kubectl("-n", namespace, "get", deployment, "-o", "jsonpath={.spec.template.spec.containers[0].args}").includes("--leader-elect-lease-duration")) {
        continue;
      }
      kubectl(
        "-n", namespace, "patch", deployment, "--type", "json", "-p",
        JSON.stringify([
          { op: "add", path: "/spec/template/spec/containers/0/args/-", value: "--leader-elect-lease-duration=60s" },
          { op: "add", path: "/spec/template/spec/containers/0/args/-", value: "--leader-elect-renew-deadline=45s" },
          { op: "add", path: "/spec/template/spec/containers/0/args/-", value: "--leader-elect-retry-period=10s" },
          { op: "replace", path: "/spec/template/spec/containers/0/livenessProbe/timeoutSeconds", value: 5 },
          { op: "replace", path: "/spec/template/spec/containers/0/livenessProbe/failureThreshold", value: 6 },
        ]),
      );
    }
  }
}

function installClusterApiProviders(): void {
  if (!succeeds("kubectl", ["get", "namespace", "capd-system"])) {
    kubectl("create", "namespace", "capd-system");
    kubectl("label", "namespace", "capd-system", "pod-security.kubernetes.io/enforce=privileged", "--overwrite");
    run("clusterctl", ["init", "--infrastructure", "docker", "--addon", "helm", "--wait-providers"], { env: { CLUSTER_TOPOLOGY: "true", EXP_CLUSTER_RESOURCE_SET: "true" } });
  }
  tolerateABusyWorkstation();
}

function waitForClusterApiControllers(): void {
  for (const namespace of clusterApiProviderNamespaces) {
    kubectl("-n", namespace, "wait", "deployment", "--all", "--for=condition=Available", "--timeout=600s");
  }
}

async function applyClusterDefinition(file: string): Promise<void> {
  for (let attempt = 1; attempt <= 5; attempt++) {
    if (succeeds("kubectl", ["apply", "--server-side", "-f", file])) {
      return;
    }
    console.error(`Cluster API webhooks not answering yet (attempt ${attempt}), waiting for the controllers`);
    waitForClusterApiControllers();
    await pause(10);
  }
  throw new Error(`kubectl apply of ${file} kept failing`);
}

function renderChoices() {
  return { environment: "workstation", monitoringOn: choiceOf("monitoring") === "on", profilingOn: choiceOf("profiling") === "on", assistantOn: choiceOf("assistant") === "on" };
}

async function declarePlatformApplications(): Promise<void> {
  const releases = JSON.parse(output("helmfile", releaseListArguments(renderChoices()), { cwd: join(repositoryRoot, "deploy") })) as HelmfileRelease[];
  const manifests = continuousDeliveryManifests({
    manifestsYaml: readFileSync(join(clusterApiDirectory, "continuous-delivery.yaml"), "utf8"),
    argoCdValuesYaml: readFileSync(join(repositoryRoot, "deploy", "argocd", "argo-cd-values.yaml"), "utf8"),
    workstationOverridesYaml: readFileSync(join(repositoryRoot, "deploy", "argocd", "argo-cd-workstation.yaml"), "utf8"),
    releases,
    deploymentRepository,
    revision: artifactTag,
  });
  const file = join(stateDirectory, "continuous-delivery.yaml");
  writeFileSync(file, manifests);
  await applyClusterDefinition(file);
}

async function declareWorkloadCluster(): Promise<void> {
  waitForClusterApiControllers();
  const clusterExists = succeeds("kubectl", ["-n", "pricing-clusters", "get", "cluster", "pricing"]);
  if (clusterExists) {
    console.log("Cluster 'pricing' already exists: changes of the ClusterClass and of its variables (control plane settings) apply when the cluster is created again, or through mise run platform:resize");
  } else {
    await applyClusterDefinition(join(clusterApiDirectory, "cluster-class.yaml"));
  }
  const storage = join(stateDirectory, "local-path-storage-configmap.yaml");
  writeFileSync(storage, kubectl("-n", "pricing-clusters", "create", "configmap", "local-path-storage", `--from-file=local-path-storage.yaml=${join(clusterApiDirectory, "local-path-storage.yaml")}`, "--dry-run=client", "-o", "yaml"));
  await applyClusterDefinition(storage);
  await applyClusterDefinition(join(clusterApiDirectory, "cluster-addons.yaml"));
  await declarePlatformApplications();
  if (!clusterExists) {
    await applyClusterDefinition(join(clusterApiDirectory, "pricing-cluster.yaml"));
  }
}

const hasWorkloadKubeconfig = () => existsSync(workloadKubeconfig) && statSync(workloadKubeconfig).size > 0;
const workloadClusterManagesItself = () => hasWorkloadKubeconfig() && succeeds("kubectl", ["get", "namespace", "capd-system", "--request-timeout=10s"], { env: { KUBECONFIG: workloadKubeconfig } });

async function waitForExistingWorkloadCluster(): Promise<void> {
  for (let attempt = 1; attempt <= 60; attempt++) {
    if (succeeds("kubectl", ["get", "--raw", "/readyz", "--request-timeout=10s"], { env: { KUBECONFIG: workloadKubeconfig } })) {
      return;
    }
    await pause(10);
  }
  throw new Error("The nodes of cluster 'pricing' exist but its API server never became ready: read 'podman logs' of the control plane before recreating anything");
}

function startRegistry(): void {
  if (!succeeds("podman", ["network", "exists", "kind"])) {
    quietly("podman", ["network", "create", "kind"]);
  }
  const allowsDeletions = () => linesOf(outputOrNothing("podman", ["inspect", registryName, "--format", "{{range .Config.Env}}{{println .}}{{end}}"])).includes("REGISTRY_STORAGE_DELETE_ENABLED=true");
  if (succeeds("podman", ["container", "exists", registryName]) && (outputOrNothing("podman", ["port", registryName, "5000/tcp"]) !== `127.0.0.1:${registryHostPort}` || !allowsDeletions())) {
    quietly("podman", ["rm", "--force", registryName]);
  }
  if (!succeeds("podman", ["container", "exists", registryName])) {
    if (succeeds("lsof", ["-nP", `-iTCP:${registryHostPort}`, "-sTCP:LISTEN"])) {
      throw new Error(`port ${registryHostPort} is already used by another process; set PRICING_REGISTRY_PORT to a free port`);
    }
    quietly("podman", ["run", "-d", "--restart=always", "--name", registryName, "--network", "kind", "-p", `127.0.0.1:${registryHostPort}:5000`, "-e", "REGISTRY_STORAGE_DELETE_ENABLED=true", "-v", "pricing-registry-data:/var/lib/registry", `docker.io/library/${registryImage}`]);
  }
  quietly("podman", ["start", registryName]);
}

const registryHas = async (repository: string, tag: string) =>
  (await fetch(`http://localhost:${registryHostPort}/v2/pricing/${repository}/manifests/${tag}`, { method: "HEAD", headers: { Accept: manifestMediaTypes } }).catch(() => undefined))?.ok ?? false;

function pushToRegistry(image: string): void {
  quietly("podman", ["push", "--quiet", "--tls-verify=false", image]);
}

function publishNativeImage(project: string, repository: string, tag: string): void {
  const archiveDirectory = mkdtempSync(join(stateDirectory, "native-image."));
  quietly("podman", [
    "run", "--rm", "-v", `${repositoryRoot}:/repository:ro`, "-v", "pricing-nuget-cache:/root/.nuget/packages", "-v", `${archiveDirectory}:/images`, nativeSdkImage, "bash", "-c",
    [
      "set -euo pipefail",
      "mkdir /work && cd /repository",
      "tar --exclude=./web/node_modules --exclude='*/bin' --exclude='*/obj' --exclude=./.local --exclude=./.git -cf - . | tar -xf - -C /work",
      `cd /work && dotnet publish ${project} -c Release -r ${runtimeIdentifier} -t:PublishContainer -p:OpenApiGenerateDocuments=false -p:ContainerArchiveOutputPath=/images/${repository}.tar -p:ContainerRepository=pricing/${repository} -p:ContainerImageTag=${tag} -v quiet`,
    ].join("\n"),
  ]);
  const local = `localhost:${registryHostPort}/pricing/${repository}:${tag}`;
  quietly("podman", ["load", "--quiet", "--input", join(archiveDirectory, `${repository}.tar`)]);
  quietly("podman", ["tag", `pricing/${repository}:${tag}`, local]);
  pushToRegistry(local);
  succeeds("podman", ["rmi", "--force", `pricing/${repository}:${tag}`, local]);
  rmSync(archiveDirectory, { recursive: true, force: true });
}

function applicationStates(): ApplicationState[] {
  return linesOf(kubectlOrNothing("-n", "argocd", "get", "applications.argoproj.io", "-o", String.raw`jsonpath={range .items[*]}{.metadata.name}{" "}{.status.sync.status}{" "}{.status.sync.revision}{" "}{.status.operationState.phase}{"\n"}{end}`)).map((line) => {
    const [name = "", syncStatus = "", revision = "", operationPhase = ""] = line.split(" ");
    return { name, syncStatus, revision, operationPhase };
  });
}

const syncWithHooks = (name: string) => succeeds("kubectl", ["-n", "argocd", "patch", `application/${name}`, "--type", "merge", "-p", forcedSynchronisation]);

function refreshEveryApplication(): void {
  for (const { name } of applicationStates()) {
    succeeds("kubectl", ["-n", "argocd", "annotate", `application/${name}`, "argocd.argoproj.io/refresh=hard", "--overwrite"]);
  }
}

export async function deliverWorkstationPlatform(): Promise<void> {
  const delivery = process.env.PRICING_DELIVERY ?? "create";
  mkdirSync(stateDirectory, { recursive: true });
  const commit = deliveredCommit();
  writeFileSync(join(stateDirectory, "delivered-commit"), `${commit}\n`);
  takeDeliveryLock();
  writeFileSync(stageTimings, "");

  const requiredFreeGigabytes = Number(process.env.PRICING_REQUIRED_FREE_GIGABYTES ?? "35");
  const availableGigabytes = freeGigabytesUnder(homedir());
  if (!machineExists() && availableGigabytes < requiredFreeGigabytes) {
    throw new Error(`only ${availableGigabytes} GiB free on the disk, the platform needs ${requiredFreeGigabytes} GiB: free some space first`);
  }

  stage(workstationHost.kind === "linux" ? "Rootful Podman of this Linux system, dedicated to the platform" : `Podman machine ${podmanMachine} (rootful, dedicated to the platform)`);
  if (workstationHost.kind === "linux" && !machineExists()) {
    throw new Error("No rootful Podman socket (podman.socket) on this system: run eng/workstation-tooling.sh install first");
  }
  if (delivery === "update" && !machineExists()) {
    throw new Error(`No Podman machine ${podmanMachine} yet: create the platform first with mise run platform:create`);
  }
  if (machineExists()) {
    useTheMachine();
  } else {
    run("podman", ["machine", "init", podmanMachine, "--rootful", "--cpus", "8", "--memory", process.env.PRICING_MACHINE_MEMORY_MB ?? "12288", "--disk-size", "60", "--now"]);
    useTheMachine();
  }
  await syncWorkstationClock();

  if (linesOf(outputOrNothing("podman", ["ps", "-a", "--filter", "label=io.x-k8s.kind.cluster=pricing", "--filter", "status=exited", "--format", "{{.Names}}"])).length > 0) {
    stage("Restarting the cluster nodes stopped with the machine, on the addresses their certificates name");
    restartStoppedNodesOnTheirAddresses();
  }
  process.env.KIND_EXPERIMENTAL_PROVIDER = "podman";

  if (clusterNodes("any").length > 0 && hasWorkloadKubeconfig()) {
    await waitForExistingWorkloadCluster();
  }
  if (delivery === "update") {
    if (!workloadClusterManagesItself()) {
      throw new Error("Cluster 'pricing' is not running: start it with mise run platform:start, or create it with mise run platform:create");
    }
    process.env.KUBECONFIG = workloadKubeconfig;
  } else if (workloadClusterManagesItself()) {
    stage("Workload cluster 'pricing' already manages itself through Cluster API");
    process.env.KUBECONFIG = workloadKubeconfig;
    tolerateABusyWorkstation();
    await declareWorkloadCluster();
  } else {
    stage("Temporary management cluster (kind) with the Cluster API Docker and Helm providers");
    if (!linesOf(outputOrNothing("kind", ["get", "clusters"])).includes("pricing-management")) {
      run("kind", ["create", "cluster", "--config", join(clusterApiDirectory, "management-cluster.yaml"), "--kubeconfig", managementKubeconfig]);
    }
    writeFileSync(managementKubeconfig, output("kind", ["get", "kubeconfig", "--name", "pricing-management"]));
    process.env.KUBECONFIG = managementKubeconfig;
    kubectl("wait", "--for=condition=Ready", "node", "--all", "--timeout=300s");
    installClusterApiProviders();
  }

  stage(`Local OCI registry ${registryName} for images and the deployment artifact`);
  startRegistry();

  const minimumFreeGigabytes = Number(process.env.PRICING_MINIMUM_FREE_GIGABYTES ?? "15");
  if (freeGigabytes() < minimumFreeGigabytes) {
    stage(`Less than ${minimumFreeGigabytes} GB free on the workstation: cleaning before building images`);
    await cleanWorkstation().catch((cleaningError: unknown) => console.error(`cleaning did not finish (${cleaningError}); checking the free space anyway`));
    if (freeGigabytes() < minimumFreeGigabytes) {
      throw new Error(`Only ${freeGigabytes()} GB free after cleaning; building images needs ${minimumFreeGigabytes} GB. Free space on macOS (IDE, Homebrew, npm caches) and run again.`);
    }
  }

  stage("Images built from their content, only when the registry does not already have them");
  const fingerprints = imageFingerprints(repositoryRoot, runtimeIdentifier);
  const registered = new Set<string>();
  for (const { repository, tag } of fingerprints) {
    if (await registryHas(repository, tag)) {
      registered.add(`${repository}:${tag}`);
      console.log(`${repository}:${tag} already built`);
    }
  }
  const toBuild = imagesToBuild(fingerprints, (repository, tag) => registered.has(`${repository}:${tag}`), choiceOf("profiling") === "on");
  const needsBuild = (repository: string) => toBuild.some((image) => image.repository === repository);
  const tagOf = (repository: string) => fingerprints.find((image) => image.repository === repository)?.tag ?? "";
  const dotnetImagesToBuild = dotnetImages.filter(({ repository }) => needsBuild(repository)).length;

  let pausedNodes: string[] = [];
  const minimumMachineMegabytes = Number(process.env.PRICING_MINIMUM_MACHINE_MEGABYTES_TO_BUILD ?? "3500");
  const machineMegabytes = availableMachineMegabytes();
  if (dotnetImagesToBuild > 0 && machineMegabytes < minimumMachineMegabytes) {
    pausedNodes = clusterNodes();
    if (pausedNodes.length > 0) {
      stage(`Cluster nodes paused while ${dotnetImagesToBuild} .NET images build: only ${machineMegabytes} MB free in the machine`);
      recordNodeAddresses(nodeAddressesFile);
      quietly("podman", ["stop", "--time", "30", ...pausedNodes]);
    }
  }

  if (toBuild.length > 0) {
    const imagesBuilt = toBuild.map(({ repository, tag }) => [repository, tag].join(":")).join(" ");
    stage(`Building ${imagesBuilt}`);
  }
  for (const { repository, project } of dotnetImages) {
    if (!needsBuild(repository)) {
      continue;
    }
    const projectDirectory = join(repositoryRoot, project);
    const projectFile = readFileSync(join(projectDirectory, `${project.split("/").at(-1)}.csproj`), "utf8");
    if (isNativeAot(projectFile)) {
      publishNativeImage(project, repository, tagOf(repository));
      continue;
    }
    run("dotnet", [
      "publish", projectDirectory, "--configuration", "Release", "-r", runtimeIdentifier, "--self-contained", "false", "-t:PublishContainer",
      `-p:ContainerRegistry=localhost:${registryHostPort}`, `-p:ContainerRepository=pricing/${repository}`, `-p:ContainerImageTag=${tagOf(repository)}`, "-p:OpenApiGenerateDocuments=false", "-v", "quiet",
    ]);
  }
  if (needsBuild("web")) {
    const web = join(repositoryRoot, "web");
    quietly("npm", ["ci", "--ignore-scripts", "--engine-strict", "--no-audit", "--no-fund"], { cwd: web });
    quietly("npm", ["run", "build"], { cwd: web });
    const image = `localhost:${registryHostPort}/pricing/web:${tagOf("web")}`;
    quietly("podman", ["build", "--quiet", "--target", "desk-built-on-the-workstation", "--ignorefile", join(web, "workstation.dockerignore"), "-t", image, web]);
    pushToRegistry(image);
  }
  for (const [repository, context] of [["dotnet-profiler", "deploy/profiling"], ["keycloak", "deploy/keycloak"], ["postgres-market-history", "deploy/postgres-market-history"]] as const) {
    if (needsBuild(repository)) {
      const image = `localhost:${registryHostPort}/pricing/${repository}:${tagOf(repository)}`;
      quietly("podman", ["build", "--quiet", "-t", image, join(repositoryRoot, context)]);
      pushToRegistry(image);
    }
  }
  if (existsSync(imageTagsFile) && statSync(imageTagsFile).size > 0) {
    copyFileSync(imageTagsFile, imageTagsFile.replace(/\.yaml$/, ".previous.yaml"));
  }
  writeFileSync(imageTagsFile, imageTagsYaml(fingerprints));
  if (pausedNodes.length > 0) {
    stage("Cluster nodes restarted on their recorded addresses");
    restartStoppedNodesOnTheirAddresses();
    await waitForExistingWorkloadCluster();
  }

  stage("Rendered manifests of every release published as an OCI artifact for Argo CD");
  process.env.PRICING_IMAGE_TAGS_FILE = imageTagsFile;
  const rendered = renderDeployment("workstation");
  const artifactDirectory = mkdtempSync(join(stateDirectory, "platform-deployment."));
  quietly("tar", ["--exclude", "._*", "--exclude", ".DS_Store", "-czf", join(artifactDirectory, "platform-deployment.tar.gz"), "-C", rendered, "."], { env: { COPYFILE_DISABLE: "1" } });
  quietly(
    "oras",
    ["push", "--plain-http", `localhost:${registryHostPort}/pricing/platform-deployment:${artifactTag}`, "--artifact-type", "application/vnd.pricing.platform.deployment", "--annotation", `org.opencontainers.image.revision=${commit}`, "platform-deployment.tar.gz:application/vnd.oci.image.layer.v1.tar+gzip"],
    { cwd: artifactDirectory },
  );
  rmSync(artifactDirectory, { recursive: true, force: true });
  const publishedRevision = output("oras", ["resolve", "--plain-http", `localhost:${registryHostPort}/pricing/platform-deployment:${artifactTag}`]);

  if (delivery === "update") {
    stage(`Argo CD applications declared for the releases installed now (monitoring ${choiceOf("monitoring") || "off"}, profiling ${choiceOf("profiling") || "off"}, assistant ${choiceOf("assistant") || "off"})`);
    await declarePlatformApplications();
  }

  if (!workloadClusterManagesItself()) {
    stage("Workload cluster 'pricing' declared through a ClusterClass");
    await declareWorkloadCluster();
    kubectl("-n", "pricing-clusters", "wait", "cluster/pricing", "--for=condition=ControlPlaneAvailable", "--timeout=900s");
    writeFileSync(workloadKubeconfig, output("clusterctl", ["get", "kubeconfig", "pricing", "--namespace", "pricing-clusters"]));
    if (workstationHost.apiServerReachedThroughLoadBalancerPort) {
      const loadBalancerAddress = outputOrNothing("podman", ["port", "pricing-lb", "6443/tcp"]).split("\n")[0] ?? "";
      const loadBalancerPort = loadBalancerAddress.slice(loadBalancerAddress.lastIndexOf(":") + 1);
      output("kubectl", ["config", "set-cluster", "pricing", `--server=https://127.0.0.1:${loadBalancerPort}`], { env: { KUBECONFIG: workloadKubeconfig } });
    }
    output("kubectl", ["wait", "--for=condition=Ready", "node", "--all", "--timeout=900s"], { env: { KUBECONFIG: workloadKubeconfig } });

    stage("Pivot: the workload cluster takes over its own Cluster API management");
    process.env.KUBECONFIG = workloadKubeconfig;
    installClusterApiProviders();
    process.env.KUBECONFIG = managementKubeconfig;
    run("clusterctl", ["move", "--namespace", "pricing-clusters", "--to-kubeconfig", workloadKubeconfig]);
    process.env.KUBECONFIG = workloadKubeconfig;
    await declareWorkloadCluster();
    run("kind", ["delete", "cluster", "--name", "pricing-management"]);
    rmSync(managementKubeconfig, { force: true });
  }
  process.env.KUBECONFIG = workloadKubeconfig;
  kubectl("-n", "pricing-clusters", "wait", "cluster/pricing", "--for=condition=Available", "--timeout=900s");

  stage("Argo CD reconciles one application per Helmfile release");
  recordNodeAddresses(nodeAddressesFile);
  while (applicationStates().length === 0) {
    await pause(5);
  }
  kubectl("-n", "argocd", "rollout", "status", "statefulset/argo-cd-argocd-application-controller", "--timeout=600s");
  kubectl("-n", "argocd", "rollout", "status", "deployment/argo-cd-argocd-repo-server", "--timeout=600s");

  for (const name of runningOperations(applicationStates())) {
    succeeds("kubectl", ["-n", "argocd", "patch", `application/${name}`, "--type", "merge", "-p", '{"status":{"operationState":{"phase":"Terminating"}}}']);
  }
  refreshEveryApplication();
  const delivered = () => {
    const declaredImages = linesOf(kubectlOrNothing("-n", "pricing", "get", "deployments", "-l", "app.kubernetes.io/part-of=pricing-platform", "-o", String.raw`jsonpath={range .items[*]}{.spec.template.spec.containers[0].image}{"\n"}{end}`));
    return servicesDeclaredOnTheBuiltTags(declaredImages, fingerprints) && everyApplicationSyncedOn(applicationStates(), publishedRevision);
  };
  for (let attempt = 1; attempt <= 120 && !delivered(); attempt++) {
    const applications = applicationStates();
    for (const name of applicationsToSynchronise(applications)) {
      syncWithHooks(name);
    }
    if (attempt % 12 === 0) {
      for (const name of applicationsWithFailedSynchronisation(applications)) {
        syncWithHooks(name);
      }
    }
    if (attempt % 24 === 0) {
      refreshEveryApplication();
    }
    await pause(5);
  }
  if (!delivered()) {
    throw new Error(`Argo CD did not deliver revision ${publishedRevision} with the built images`);
  }
  await followPlatformDelivery(Number(process.env.PRICING_DELIVERY_TIMEOUT_MINUTES ?? "30"));
  await recoverGatewayAddress();

  stage("Delivery verified: the trader signs in and an option chain streams on a fresh spot");
  verifyDelivery("https://pricing.localtest.me:8443");

  stage("Workstation cleaned now that the built images are delivered");
  await cleanWorkstation().catch((cleaningError: unknown) => console.error(`Cleaning failed (${cleaningError}); run mise run workstation:clean`));

  await openWorkstationPlatform();
}

export async function deliverWithStageTimings(): Promise<void> {
  try {
    await deliverWorkstationPlatform();
  } finally {
    if (existsSync(join(deliveryLock, "pid")) && readFileSync(join(deliveryLock, "pid"), "utf8").trim() === `${process.pid}`) {
      printStageTimings();
      rmSync(deliveryLock, { recursive: true, force: true });
    }
  }
}

if (import.meta.main) {
  await deliverWithStageTimings();
}
