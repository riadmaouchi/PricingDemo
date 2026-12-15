import { existsSync, statSync } from "node:fs";
import { outputOrNothing, pause, quietly, run, succeeds } from "./externalCommands.ts";
import { followPlatformDelivery } from "./followPlatformDeliveryCommand.ts";
import { openWorkstationPlatform, workloadKubeconfig } from "./openWorkstationPlatformCommand.ts";
import { podmanMachine, syncWorkstationClock } from "./workstationClock.ts";
import { nodeAddressesFile, restartStoppedNodesOnTheirAddresses } from "./workstationNodes.ts";

export async function startWorkstationPlatform(): Promise<void> {
  process.env.KUBECONFIG = workloadKubeconfig;
  if (!existsSync(nodeAddressesFile) || statSync(nodeAddressesFile).size === 0) {
    throw new Error("no recorded platform: run mise run platform:create");
  }
  if (outputOrNothing("podman", ["machine", "inspect", podmanMachine, "--format", "{{.State}}"]) !== "running") {
    run("podman", ["machine", "start", podmanMachine]);
  }
  quietly("podman", ["system", "connection", "default", `${podmanMachine}-root`]);
  await syncWorkstationClock();
  if (succeeds("podman", ["container", "exists", "pricing-registry"]) && outputOrNothing("podman", ["inspect", "pricing-registry", "--format", "{{.State.Running}}"]) !== "true") {
    quietly("podman", ["start", "pricing-registry"]);
    console.log("Local registry pricing-registry started: the nodes pull every platform image from it");
  }
  restartStoppedNodesOnTheirAddresses();
  for (let attempt = 1; !succeeds("kubectl", ["get", "--raw", "/readyz", "--request-timeout=10s"]); attempt++) {
    if (attempt === 90) {
      throw new Error("The API server of cluster 'pricing' did not become ready: read 'podman logs' of the control plane");
    }
    await pause(5);
  }
  await followPlatformDelivery(20);
  await openWorkstationPlatform();
}

if (import.meta.main) {
  await startWorkstationPlatform();
}
