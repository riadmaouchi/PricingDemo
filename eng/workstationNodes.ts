import { existsSync, readFileSync, renameSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { linesOf, output, outputOrNothing, quietly, run, stateDirectory, succeeds } from "./externalCommands.ts";

export const nodeAddressesFile = join(stateDirectory, "node-addresses");
export const clusterNodesLabel = "label=io.x-k8s.kind.cluster=pricing";

export interface NodeAddress {
  node: string;
  ipv4: string;
  ipv6: string;
}

export function nodeAddressesOf(text: string): NodeAddress[] {
  return linesOf(text).flatMap((line) => {
    const [node, ipv4, ipv6 = ""] = line.split(/\s+/);
    return node && ipv4 ? [{ node, ipv4, ipv6 }] : [];
  });
}

export const nodeAddressesText = (addresses: readonly NodeAddress[]) => addresses.map(({ node, ipv4, ipv6 }) => `${node} ${ipv4} ${ipv6}\n`).join("");

export function withMissingNodes(recorded: readonly NodeAddress[], running: readonly NodeAddress[]): NodeAddress[] {
  return [...recorded, ...running.filter((candidate) => !recorded.some((known) => known.node === candidate.node))];
}

export function connectArguments(address: NodeAddress): string[] {
  return ["network", "connect", "--ip", address.ipv4, ...(address.ipv6 ? ["--ip6", address.ipv6] : []), "--alias", address.node, "kind", address.node];
}

export const clusterNodes = (status: "running" | "any" = "running") => linesOf(outputOrNothing("podman", ["ps", ...(status === "any" ? ["-a"] : []), "--filter", clusterNodesLabel, "--format", "{{.Names}}"]));

const networkField = (node: string, fieldName: string) => output("podman", ["inspect", node, "--format", `{{range .NetworkSettings.Networks}}{{.${fieldName}}}{{end}}`]);

export const runningNodeAddresses = () => clusterNodes().map((node) => ({ node, ipv4: networkField(node, "IPAddress"), ipv6: networkField(node, "GlobalIPv6Address") }));

export const recordedNodeAddresses = (file = nodeAddressesFile) => (existsSync(file) ? nodeAddressesOf(readFileSync(file, "utf8")) : []);

export function recordNodeAddresses(file = nodeAddressesFile): void {
  writeFileSync(`${file}.tmp`, nodeAddressesText(runningNodeAddresses()));
  renameSync(`${file}.tmp`, file);
}

export function recordMissingNodeAddresses(file = nodeAddressesFile): void {
  writeFileSync(file, nodeAddressesText(withMissingNodes(recordedNodeAddresses(file), runningNodeAddresses())));
}

export function restartStoppedNodesOnTheirAddresses(file = nodeAddressesFile): void {
  for (const address of recordedNodeAddresses(file)) {
    if (outputOrNothing("podman", ["inspect", address.node, "--format", "{{.State.Status}}"]) !== "exited") {
      continue;
    }
    succeeds("podman", ["network", "disconnect", "kind", address.node]);
    run("podman", connectArguments(address));
    quietly("podman", ["start", address.node]);
  }
}

if (import.meta.main) {
  const [action, file = nodeAddressesFile] = process.argv.slice(2);
  if (action === "record") {
    recordNodeAddresses(file);
  } else if (action === "restart") {
    restartStoppedNodesOnTheirAddresses(file);
  } else {
    throw new Error("usage: workstationNodes.ts record|restart [addresses file]");
  }
}
