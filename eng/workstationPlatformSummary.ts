export interface PlatformAccess {
  publicHost: string;
  publicHttpsPort: string;
  keycloakPassword: string;
  argoCdPassword: string;
  grafanaPassword: string;
  monitoringOn: boolean;
  kubeconfig: string;
}

export function platformSummary(access: PlatformAccess): string {
  const address = `${access.publicHost}:${access.publicHttpsPort}`;
  const grafana = access.monitoringOn
    ? `https://grafana.${address}          (admin / ${access.grafanaPassword || "not generated yet"})`
    : "off on the workstation; turn it on with: mise run platform:monitoring on";
  return [
    "",
    `  Desk UI          https://${address}`,
    `  Client site      https://client.${address}/client.html`,
    `  Identity         https://identity.${address}/admin   (platform-admin / ${access.keycloakPassword})`,
    `  Grafana          ${grafana}`,
    `  Argo CD          kubectl -n argocd port-forward service/argo-cd-argocd-server 8081:80 -> http://localhost:8081 (admin / ${access.argoCdPassword})`,
    "  Trader account   trader / trader (password change required at first sign-in)",
    "  Client account   client / client (password change required at first sign-in)",
    `  Kubeconfig       export KUBECONFIG=${access.kubeconfig}`,
  ].join("\n");
}
