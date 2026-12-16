import { spawn } from "node:child_process";
import { join } from "node:path";
import { installedTool } from "./installedTools.ts";
import { outputOrNothing, pause, quietly, repositoryRoot, run, stateDirectory } from "./externalCommands.ts";
import { hubbleConverged } from "./workstationMachine.ts";

process.env.KUBECONFIG ??= join(stateDirectory, "pricing.kubeconfig");
const [choice = "", ...observeFlags] = process.argv.slice(2);

if (choice === "observe") {
  const forward = spawn(installedTool("kubectl"), ["-n", "kube-system", "port-forward", "service/hubble-relay", "4245:80"], { stdio: "ignore" });
  try {
    await pause(2);
    run("hubble", ["observe", "--server", "localhost:4245", "--namespace", "pricing", "--follow", ...observeFlags]);
  } finally {
    forward.kill();
  }
} else if (choice === "ui") {
  console.log("Hubble UI on http://localhost:12000 (Ctrl+C to stop)");
  run("kubectl", ["-n", "kube-system", "port-forward", "service/hubble-ui", "12000:80"]);
} else if (choice === "on" || choice === "off") {
  quietly("kubectl", ["apply", "--server-side", "-f", join(repositoryRoot, "deploy", "cluster-api", "cluster-addons.yaml")]);
  quietly("kubectl", ["-n", "pricing-clusters", "label", "cluster", "pricing", `pricing.platform/hubble=${choice}`, "--overwrite"]);
  console.log(`Cilium values rendered again by Cluster API (Hubble ${choice}); waiting for the Cilium release`);
  for (let attempt = 1; ; attempt++) {
    const releaseReady = outputOrNothing("kubectl", ["-n", "pricing-clusters", "get", "helmreleaseproxies", "-l", "helmreleaseproxy.addons.cluster.x-k8s.io/helmchartproxy-name=cilium", "-o", 'jsonpath={.items[0].status.conditions[?(@.type=="Ready")].status}']);
    const relay = outputOrNothing("kubectl", ["-n", "kube-system", "get", "deployment", "hubble-relay", "-o", "jsonpath={.status.availableReplicas}"]);
    if (hubbleConverged(choice, releaseReady, relay)) {
      console.log(`Hubble ${choice}`);
      break;
    }
    if (attempt === 60) {
      throw new Error("Cilium did not converge within 5 minutes; read kubectl -n pricing-clusters describe helmreleaseproxies and the cilium pods");
    }
    await pause(5);
  }
} else {
  const current = outputOrNothing("kubectl", ["-n", "pricing-clusters", "get", "cluster", "pricing", "-o", String.raw`jsonpath={.metadata.labels.pricing\.platform/hubble}`]) || "off";
  console.error(`usage: mise run platform:hubble on|off|observe [hubble observe flags]|ui (currently ${current})`);
  process.exitCode = 2;
}
