export interface PlatformAccess {
  publicHost: string;
  publicHttpsPort: string;
  monitoringOn: boolean;
  kubeconfig: string;
}

export const passwordCommand = (namespace: string, secret: string, key: string) => `kubectl -n ${namespace} get secret ${secret} -o go-template='{{index .data "${key}" | base64decode}}'`;

export function platformSummary(access: PlatformAccess): string {
  const address = `${access.publicHost}:${access.publicHttpsPort}`;
  const grafana = access.monitoringOn
    ? `https://grafana.${address}          (admin)`
    : "off on the workstation; turn it on with: mise run platform:monitoring on";
  return [
    "",
    `  Desk UI          https://${address}`,
    `  Client site      https://client.${address}/client.html`,
    `  Identity         https://identity.${address}/admin   (platform-admin)`,
    `  Grafana          ${grafana}`,
    `  Argo CD          kubectl -n argocd port-forward service/argo-cd-argocd-server 8081:80 -> http://localhost:8081 (admin)`,
    "  Trader account   trader / trader (password change required at first sign-in)",
    "  Client account   client / client (password change required at first sign-in)",
    `  Kubeconfig       export KUBECONFIG=${access.kubeconfig}`,
    "  Passwords        never printed; once the kubeconfig is exported, read the one you need with:",
    `    Identity       ${passwordCommand("pricing", "pricing-platform-oidc-clients", "keycloak-admin")}`,
    `    Argo CD        ${passwordCommand("argocd", "argocd-initial-admin-secret", "password")}`,
    ...(access.monitoringOn ? [`    Grafana        ${passwordCommand("monitoring", "grafana-admin", "admin-password")}`] : []),
  ].join("\n");
}
