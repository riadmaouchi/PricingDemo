import { mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { announce, output, quietly, run, stateDirectory, succeeds } from "./externalCommands.ts";
import { startWorkstationPlatform } from "./startWorkstationPlatformCommand.ts";
import { stopWorkstationPlatform } from "./stopWorkstationPlatformCommand.ts";
import { podmanMachine, workstationHost } from "./workstationHostCommands.ts";
import { withApiServerMemoryLimit } from "./workstationMachine.ts";
import { clusterNodes } from "./workstationNodes.ts";

const wantedMegabytes = Number(process.env.PRICING_MACHINE_MEMORY_MB ?? "12288");
const apiServerMemoryLimit = process.env.PRICING_API_SERVER_MEMORY_LIMIT ?? "1536MiB";
const deliveryLock = join(stateDirectory, "delivery.lock");
const apiServerManifest = "/etc/kubernetes/manifests/kube-apiserver.yaml";

mkdirSync(stateDirectory, { recursive: true });
try {
  mkdirSync(deliveryLock);
} catch {
  const holder = readFileSync(join(deliveryLock, "pid"), { encoding: "utf8", flag: "a+" }).trim();
  if (holder && succeeds("kill", ["-0", holder])) {
    throw new Error(`A delivery (process ${holder}) is running: resize the machine once it is over`);
  }
  rmSync(deliveryLock, { recursive: true, force: true });
  mkdirSync(deliveryLock);
}
writeFileSync(join(deliveryLock, "pid"), `${process.pid}`);
let restartPlatform = false;
try {
  announce(`kube-apiserver heap capped at ${apiServerMemoryLimit} (GOMEMLIMIT), as the ClusterClass declares for new clusters`);
  for (const node of clusterNodes().filter((candidate) => succeeds("podman", ["exec", candidate, "test", "-f", apiServerManifest]))) {
    const directory = mkdtempSync(join(tmpdir(), "kube-apiserver-"));
    const manifest = join(directory, "kube-apiserver.yaml");
    quietly("podman", ["cp", `${node}:${apiServerManifest}`, manifest]);
    const capped = withApiServerMemoryLimit(readFileSync(manifest, "utf8"), apiServerMemoryLimit);
    if (capped === undefined) {
      console.log(`${node}: already capped`);
    } else {
      writeFileSync(manifest, capped);
      quietly("podman", ["cp", manifest, `${node}:${apiServerManifest}`]);
      console.log(`${node}: kube-apiserver restarts with GOMEMLIMIT=${apiServerMemoryLimit}`);
    }
    rmSync(directory, { recursive: true, force: true });
  }
  if (workstationHost.kind === "linux") {
    announce(String.raw`The memory of this Linux system is not resized from inside: on WSL set memory=${wantedMegabytes / 1024}GB in %UserProfile%\.wslconfig, then wsl --shutdown`);
  } else {
    resizeThePodmanMachine();
  }
} finally {
  rmSync(deliveryLock, { recursive: true, force: true });
}
if (restartPlatform) {
  await startWorkstationPlatform();
}

function resizeThePodmanMachine(): void {
  const currentMegabytes = Number(output("podman", ["machine", "inspect", podmanMachine, "--format", "{{.Resources.Memory}}"]));
  if (currentMegabytes >= wantedMegabytes) {
    announce(`Podman machine ${podmanMachine} already has ${currentMegabytes} MB`);
  } else {
    announce(`Podman machine ${podmanMachine}: ${currentMegabytes} MB → ${wantedMegabytes} MB (the platform stops and starts again)`);
    stopWorkstationPlatform();
    run("podman", ["machine", "stop", podmanMachine]);
    run("podman", ["machine", "set", "--memory", `${wantedMegabytes}`, podmanMachine]);
    restartPlatform = true;
  }
}
