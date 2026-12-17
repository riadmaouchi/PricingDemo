import { outputOrNothing, pause, quietly } from "./externalCommands.ts";
import { type GatewayResource, gatewaysWithoutAddress } from "./gatewayAddress.ts";

const envoyGatewayNamespace = "envoy-gateway-system";

function unaddressedGateways(): string[] {
  const listing = outputOrNothing("kubectl", ["get", "gateways.gateway.networking.k8s.io", "--all-namespaces", "-o", "json"]);
  return listing ? gatewaysWithoutAddress(JSON.parse(listing) as { items: GatewayResource[] }) : [];
}

export async function recoverGatewayAddress(): Promise<void> {
  const stuck = unaddressedGateways();
  if (stuck.length === 0) {
    return;
  }
  console.log(`Gateway without an address (${stuck.join(", ")}): restarting Envoy Gateway so it assigns one again`);
  quietly("kubectl", ["-n", envoyGatewayNamespace, "rollout", "restart", "deployment/envoy-gateway"]);
  quietly("kubectl", ["-n", envoyGatewayNamespace, "rollout", "status", "deployment/envoy-gateway", "--timeout=180s"]);
  for (let attempt = 0; attempt < 36; attempt++) {
    if (unaddressedGateways().length === 0) {
      console.log("Gateway address assigned again");
      return;
    }
    await pause(5);
  }
  throw new Error(`Gateway still without an address after restarting Envoy Gateway: ${unaddressedGateways().join(", ")}; read 'kubectl -n ${envoyGatewayNamespace} logs deployment/envoy-gateway'`);
}

if (import.meta.main) {
  await recoverGatewayAddress();
}
