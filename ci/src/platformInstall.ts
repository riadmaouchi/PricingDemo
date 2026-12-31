export const notReadyReportIntervalInSeconds = 120;

export const k3sServerCommand =
  "k3s server --bind-address $(ip route | grep src | awk '{print $NF}') --disable traefik --disable metrics-server --egress-selector-mode=disabled --cluster-init";

export const containerRuntimeLog = "/var/lib/rancher/k3s/agent/containerd/containerd.log";

const refusalsBetweenReports = 20;

export const whatHoldsThePods = [
  "echo 'held pods: every process of the node, with where the kernel waits'",
  "for process in /proc/[0-9]*; do echo \"held pods: ${process#/proc/} parent $(awk '/^PPid/ { print $2 }' $process/status 2>/dev/null) state $(awk '/^State/ { print $2 }' $process/status 2>/dev/null) waits $(cat $process/wchan 2>/dev/null) $(tr '\\0' ' ' < $process/cmdline 2>/dev/null | cut -c1-160)\"; done",
  "echo \"held pods: xtables lock $(ls -i /run/xtables.lock 2>/dev/null)\"",
  "sed 's/^/held pods: lock /' /proc/locks 2>/dev/null",
  "awk '$5 != \"Live\" { print \"held pods: module not live \" $0 }' /proc/modules 2>/dev/null",
].join("\n");

export function k3sServerWithContainerRuntimeWarnings(log = containerRuntimeLog, server = `exec ${k3sServerCommand}`, report = whatHoldsThePods): string {
  return [
    `mkdir -p "$(dirname ${log})"`,
    `touch ${log}`,
    `cat > ${log}.report <<'REPORT'\n${report}\nREPORT`,
    `(tail -n +1 -F ${log} | awk '/level=(warning|error|fatal)/ { print "containerd: " $0; fflush() } /failed to reserve sandbox name/ && refusals++ % ${refusalsBetweenReports} == 0 { system("sh ${log}.report") }') &`,
    server,
  ].join("\n");
}

const notReady = (readyColumn: number, statusColumn: number, printed: string) =>
  `awk '{ split($${readyColumn}, ready, "/"); if (ready[1] != ready[2] && $${statusColumn} != "Completed") print ${printed} }'`;

export function podsNotReadyReport(): string {
  return [
    "report_pods_not_ready() {",
    `  echo "=== pods not ready"`,
    `  kubectl get pods --all-namespaces --no-headers | ${notReady(3, 4, "")}`,
    `  for pod in $(kubectl --namespace pricing get pods --no-headers | ${notReady(2, 3, "$1")}); do`,
    `    echo "=== pricing/$pod"`,
    `    kubectl --namespace pricing logs "$pod" --all-containers --tail=40 2>&1`,
    `    kubectl --namespace pricing get events --field-selector "involvedObject.name=$pod" --no-headers 2>&1 | tail -5`,
    "  done",
    `  for pod in $(kubectl --namespace pricing get pods --no-headers -o custom-columns=NAME:.metadata.name | grep -E -- '-pooler-|-migrate-database'); do`,
    `    echo "=== pricing/$pod (database path)"`,
    `    kubectl --namespace pricing logs "$pod" --all-containers --tail=20 2>&1`,
    "  done",
    "}",
  ].join("\n");
}

export const clusterReadinessAttempts = 150;

export function clusterReadyBeforeInstall(): string {
  return [
    "attempt=0",
    "until kubectl get --raw /readyz >/dev/null 2>&1; do",
    "  attempt=$((attempt + 1))",
    `  if [ "$attempt" -ge ${clusterReadinessAttempts} ]; then echo "the API server of the cluster never became ready"; kubectl get --raw '/readyz?verbose'; exit 1; fi`,
    "  sleep 2",
    "done",
  ].join("\n");
}

const localPlatformValues = (imageRegistry: string) => [
  `imageRegistry=${imageRegistry}`,
  "imagePullPolicy=IfNotPresent",
  "logsAndTraces=false",
  "chaosExperiments=false",
  "traderAbsenceTimeout=00:00:00",
  "simulatedMarket=true",
  "simulatedVenueRefusingOrders=OKX",
  "simulatedAssistant=true",
];

export const releasesThatNeedNoPlatformImage = "name!=pricing-platform";
export const releaseThatRunsThePlatformImages = "name=pricing-platform";

export function helmfileApply(selector: string, imageRegistry: string, moreValues: readonly string[] = []): string[] {
  return [
    "helmfile",
    "--environment",
    "local",
    "--selector",
    selector,
    ...[...localPlatformValues(imageRegistry), ...moreValues].flatMap((value) => ["--state-values-set", value]),
    "apply",
    "--skip-diff-on-install",
  ];
}

export function installedWithPodReports(install: readonly string[]): string {
  return [
    clusterReadyBeforeInstall(),
    podsNotReadyReport(),
    `(while true; do sleep ${notReadyReportIntervalInSeconds}; report_pods_not_ready; done) &`,
    "reporter=$!",
    `if ${install.join(" ")}; then kill "$reporter"; exit 0; fi`,
    `kill "$reporter"`,
    "report_pods_not_ready",
    "exit 1",
  ].join("\n");
}

export const workloadsReportedAfterFailedSmokeTests = [
  "deployment/gateway",
  "deployment/pricing-silo",
  "statefulset/market-data-feeder",
  "deployment/instruments-api",
  "deployment/pricing-parameters-api",
];

export function smokeTestsWithPlatformReport(smokeTests: string): string {
  return [
    `if ${smokeTests}; then exit 0; fi`,
    `for context in test-results/*/error-context.md; do echo "=== $context"; head -400 "$context"; done`,
    `for workload in ${workloadsReportedAfterFailedSmokeTests.join(" ")}; do echo "=== pricing/$workload"; kubectl --namespace pricing logs "$workload" --all-containers --tail=60 2>&1; done`,
    "exit 1",
  ].join("\n");
}

export const recordingsOfTheScenarios = "test-results";

export function smokeTestPassesOf(pullRequest: string): number {
  return pullRequest ? 1 : 2;
}

export function smokeTests(passes: number): string {
  return `npx playwright test --project chromium --grep @smoke --repeat-each ${passes} --retries 0 --reporter list`;
}

const apiConformanceScenario = "apiConformance";

const answersAgainstTheDocuments = (depth: "night" | "change") => `API_CONFORMANCE_DEPTH=${depth} node /workspace/eng/apiConformanceCommand.ts`;

export function scenariosAfterTheSmokeTests(pullRequest: string, changedScenarios: string): string | null {
  const played = "KUBE_CONTEXT=$(kubectl config current-context) FILMS_THE_SCENARIOS=1 npx playwright test --project chromium --retries 0 --reporter list";
  if (!pullRequest) {
    return `${played} --grep @nightly && ${played} --grep @outage && ${answersAgainstTheDocuments("night")}`;
  }
  const changed = changedScenarios.split(",").filter((name) => /^[A-Za-z]+$/.test(name));
  const files = changed.filter((name) => name !== apiConformanceScenario).map((name) => `e2e/${name}.spec.ts`);
  const scenarios = [
    ...(files.length === 0 ? [] : [`${played} --grep-invert '@smoke|@calibration' --pass-with-no-tests ${files.join(" ")}`]),
    ...(changed.includes(apiConformanceScenario) ? [answersAgainstTheDocuments("change")] : []),
  ];
  return scenarios.length === 0 ? null : scenarios.join(" && ");
}

export function throughTheEdge(tests: string): string {
  return [
    "set -e",
    "edge=$(kubectl -n envoy-gateway-system get service -l gateway.envoyproxy.io/owning-gateway-name -o jsonpath='{.items[0].metadata.name}')",
    "while true; do kubectl -n envoy-gateway-system port-forward service/$edge 443:443 >>/tmp/edge.log 2>&1 || true; sleep 0.2; done &",
    "attempts=0",
    "until node -e \"require('net').connect(443, '127.0.0.1').on('connect', () => process.exit(0)).on('error', () => process.exit(1))\"; do attempts=$((attempts + 1)); if [ $attempts -ge 90 ]; then cat /tmp/edge.log; exit 1; fi; sleep 1; done",
    tests,
  ].join("\n");
}

export const referenceDataJob = "reference-data-reconciled-once";

export function referenceDataReconciledOnce(): string {
  return [
    `kubectl --namespace pricing create job --from=cronjob/instruments-api-reconcile-option-chains ${referenceDataJob}`,
    `kubectl --namespace pricing wait --for=condition=complete job/${referenceDataJob} --timeout=10m`,
  ].join(" && ");
}

