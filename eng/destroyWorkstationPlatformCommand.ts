import { existsSync, readdirSync, readFileSync, rmSync } from "node:fs";
import { join } from "node:path";
import { run, stateDirectory, succeeds } from "./externalCommands.ts";
import { podmanMachine, workstationHost } from "./workstationHostCommands.ts";

if (workstationHost.kind === "podman-machine" && succeeds("podman", ["machine", "inspect", podmanMachine])) {
  succeeds("podman", ["machine", "stop", podmanMachine]);
  run("podman", ["machine", "rm", "--force", podmanMachine]);
}
const portForwardPid = join(stateDirectory, "gateway-port-forward.pid");
if (existsSync(portForwardPid)) {
  succeeds("kill", [readFileSync(portForwardPid, "utf8").trim()]);
  succeeds("pkill", ["-f", "port-forward.*8443:443"]);
  rmSync(portForwardPid, { force: true });
}
succeeds("podman", ["rm", "--force", "pricing-gateway-proxy"]);
if (existsSync(stateDirectory)) {
  for (const kubeconfig of readdirSync(stateDirectory).filter((name) => name.endsWith(".kubeconfig"))) {
    rmSync(join(stateDirectory, kubeconfig), { force: true });
  }
}
