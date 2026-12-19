import { existsSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { outputOrNothing, pause, quietly, stateDirectory, succeeds } from "./externalCommands.ts";
import { trustInTheUserStoreCommand, windowsCertificateTool } from "./windowsHost.ts";
import { isWsl } from "./workstationHostCommands.ts";
import { platformSummary } from "./workstationPlatformSummary.ts";

const publicHost = "pricing.localtest.me";
const publicHttpsPort = "8443";
const gatewayProxyImage = "docker.io/alpine/socat:1.8.1.3";
export const workloadKubeconfig = join(stateDirectory, "pricing.kubeconfig");

const kubectl = (...args: string[]) => outputOrNothing("kubectl", args, { env: { KUBECONFIG: workloadKubeconfig } });
const secretValue = (namespace: string, secret: string, key: string) => {
  const escapedKey = key.replaceAll(".", String.raw`\.`);
  const encoded = kubectl("-n", namespace, "get", "secret", secret, "-o", `jsonpath={.data.${escapedKey}}`);
  return encoded ? Buffer.from(encoded, "base64").toString("utf8") : "";
};

function trustTheGatewayCertificateOnWindows(): void {
  if (!isWsl()) {
    return;
  }
  const certificate = secretValue("pricing", "pricing-platform-public-tls", "tls.crt");
  if (!certificate) {
    console.log("The gateway certificate is not issued yet: the Windows browser will warn until the next platform:open");
    return;
  }
  const directory = mkdtempSync(join(tmpdir(), "gateway-certificate-"));
  const file = join(directory, "gateway.crt");
  writeFileSync(file, certificate);
  if (succeeds(windowsCertificateTool, trustInTheUserStoreCommand(outputOrNothing("wslpath", ["-w", file])))) {
    console.log(`The Windows browser trusts https://${publicHost}:${publicHttpsPort} (certificate in the user store)`);
  }
  rmSync(directory, { recursive: true, force: true });
}

export async function openWorkstationPlatform(): Promise<void> {
  const gatewayService = kubectl("-n", "envoy-gateway-system", "get", "service", "-l", "gateway.envoyproxy.io/owning-gateway-name", "-o", "jsonpath={.items[0].metadata.name}");
  const gatewayNodePort = kubectl("-n", "envoy-gateway-system", "get", "service", gatewayService, "-o", "jsonpath={.spec.ports[?(@.port==443)].nodePort}");
  const gatewayNodeAddress = kubectl("get", "nodes", "-l", "!node-role.kubernetes.io/control-plane", "-o", 'jsonpath={.items[0].status.addresses[?(@.type=="InternalIP")].address}');
  if (!gatewayNodePort) {
    throw new Error(`the gateway service ${gatewayService} has no node port: is gatewayServiceType NodePort in the workstation environment?`);
  }
  const gatewayTarget = `${gatewayNodeAddress}:${gatewayNodePort}`;
  const portForwardPid = join(stateDirectory, "gateway-port-forward.pid");
  if (existsSync(portForwardPid)) {
    succeeds("kill", [readFileSync(portForwardPid, "utf8").trim()]);
    succeeds("pkill", ["-f", `port-forward.*${publicHttpsPort}:443`]);
    rmSync(portForwardPid, { force: true });
  }
  if (outputOrNothing("podman", ["inspect", "pricing-gateway-proxy", "--format", '{{index .Config.Labels "pricing.platform/target"}}']) !== gatewayTarget) {
    succeeds("podman", ["rm", "--force", "pricing-gateway-proxy"]);
    quietly("podman", ["run", "-d", "--restart=always", "--name", "pricing-gateway-proxy", "--network", "kind", "--label", `pricing.platform/target=${gatewayTarget}`, "-p", `127.0.0.1:${publicHttpsPort}:${publicHttpsPort}`, gatewayProxyImage, `tcp-listen:${publicHttpsPort},fork,reuseaddr`, `tcp-connect:${gatewayTarget}`]);
  }
  quietly("podman", ["start", "pricing-gateway-proxy"]);
  for (let attempt = 0; attempt < 30 && !succeeds("curl", ["-sk", "-o", "/dev/null", "--max-time", "2", `https://${publicHost}:${publicHttpsPort}/`]); attempt++) {
    await pause(1);
  }
  trustTheGatewayCertificateOnWindows();
  const monitoringFile = join(stateDirectory, "monitoring");
  console.log(
    platformSummary({
      publicHost,
      publicHttpsPort,
      keycloakPassword: secretValue("pricing", "pricing-platform-oidc-clients", "keycloak-admin"),
      argoCdPassword: secretValue("argocd", "argocd-initial-admin-secret", "password"),
      grafanaPassword: secretValue("monitoring", "grafana-admin", "admin-password") || secretValue("monitoring", "kube-prometheus-stack-grafana", "admin-password"),
      monitoringOn: existsSync(monitoringFile) && readFileSync(monitoringFile, "utf8").trim() === "on",
      kubeconfig: workloadKubeconfig,
    }),
  );
}

if (import.meta.main) {
  await openWorkstationPlatform();
}
