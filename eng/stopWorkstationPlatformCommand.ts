import { quietly, succeeds } from "./externalCommands.ts";
import { clusterNodes, recordMissingNodeAddresses } from "./workstationNodes.ts";

export function stopWorkstationPlatform(): void {
  recordMissingNodeAddresses();
  succeeds("podman", ["stop", "pricing-gateway-proxy"]);
  const nodes = clusterNodes();
  if (nodes.length > 0) {
    quietly("podman", ["stop", ...nodes]);
  }
  console.log("Kubernetes platform stopped; its nodes keep their state and addresses. Start it again with: mise run platform:start");
}

if (import.meta.main) {
  stopWorkstationPlatform();
}
