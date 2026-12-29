export const platformValuesInTheMesh = ["meshMutualTls=true", "meshPlatform=k3d"];

const callersNamespace = "monitoring";
const calledService = "http://gateway.pricing:8080/health";
const curlImage = "curlimages/curl:8.17.0";
const refusedByTheMesh = [52, 56];
const secondsForACall = 180;
const secondsForTheMeasures = 300;
const everyTargetAnswers = 'sum(up{namespace="pricing"}) == count(up{namespace="pricing"})';

export const nodeWhoseMountsReachItsAgents = (server: string) => `mount --make-rshared /\n${server}`;

export function onlyTheMeshEnters(): string {
  return [
    "exit_code_of_a_call() {",
    `  kubectl --namespace ${callersNamespace} run "$1" --image=${curlImage} --restart=Never --labels="$2" --command -- curl --silent --show-error --max-time 10 --retry 5 --retry-delay 3 --retry-all-errors ${calledService} >/dev/null`,
    "  waited=0; code=",
    `  while [ -z "$code" ] && [ "$waited" -lt ${secondsForACall} ]; do`,
    `    code=$(kubectl --namespace ${callersNamespace} get pod "$1" -o jsonpath='{.status.containerStatuses[0].state.terminated.exitCode}')`,
    "    sleep 2; waited=$((waited + 2))",
    "  done",
    `  echo "\${code:-none}"`,
    "}",
    "report_the_mesh() {",
    `  kubectl --namespace ${callersNamespace} logs "$1" --tail=20 2>&1`,
    "  kubectl --namespace istio-system logs daemonset/ztunnel --tail=60 2>&1",
    "}",
    "member=$(exit_code_of_a_call caller-of-the-mesh istio.io/dataplane-mode=ambient)",
    `if [ "$member" != 0 ]; then echo "a caller of the mesh did not reach the gateway: curl ended with $member"; report_the_mesh caller-of-the-mesh; exit 1; fi`,
    "stranger=$(exit_code_of_a_call stranger-to-the-mesh istio.io/dataplane-mode=none)",
    'case "$stranger" in',
    `  ${refusedByTheMesh.join("|")}) echo "the mesh lets its callers in and refuses a stranger the network policies let through" ;;`,
    `  *) echo "a stranger to the mesh was not refused by it: curl ended with $stranger"; report_the_mesh stranger-to-the-mesh; exit 1 ;;`,
    "esac",
  ].join("\n");
}

export function everyMeasureIsStillRead(): string {
  const query = `/api/v1/namespaces/${callersNamespace}/services/prometheus-operated:9090/proxy/api/v1/query?query=${encodeURIComponent(everyTargetAnswers)}`;
  return [
    "waited=0",
    `until kubectl get --raw '${query}' 2>&1 | grep -q '"value"'; do`,
    `  if [ "$waited" -ge ${secondsForTheMeasures} ]; then echo "Prometheus does not reach every target of the platform:"; kubectl get --raw '/api/v1/namespaces/${callersNamespace}/services/prometheus-operated:9090/proxy/api/v1/query?query=${encodeURIComponent('up{namespace="pricing"}')}'; exit 1; fi`,
    "  sleep 5; waited=$((waited + 5))",
    "done",
    'echo "Prometheus reads every target of the platform through the mesh"',
  ].join("\n");
}
