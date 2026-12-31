import { spawnSync } from "node:child_process";
import { existsSync, statfsSync } from "node:fs";
import { windowsDriveOf, freeBytesCommand, gigabytesOf, isWslOf, localApplicationDataCommand, windowsPowerShell } from "./windowsHost.ts";
import { installedTool } from "./installedTools.ts";
import { linesOf, output, outputOrNothing, quietly, run } from "./externalCommands.ts";
import { availableMegabytesOf, hostKindOf, rootfulPodmanSocket, workstationHostOf, type HostCommand } from "./workstationHost.ts";

export const workstationHost = workstationHostOf(hostKindOf(process.platform, process.env.PRICING_WORKSTATION_HOST), process.env.PRICING_PODMAN_MACHINE ?? "pricing", process.platform);
export const podmanMachine = workstationHost.machine;
if (workstationHost.containerHost !== undefined) {
  process.env.CONTAINER_HOST ??= workstationHost.containerHost;
}

const outputOf = (command: HostCommand) => output(command.tool, command.args, { input: command.input });
const outputOrNothingOf = (command: HostCommand) => outputOrNothing(command.tool, command.args, { input: command.input });

export const machineIsRunning = () => workstationHost.isRunning(outputOrNothingOf(workstationHost.state));

export function machineExists(): boolean {
  if (workstationHost.kind === "linux") {
    return outputOrNothing("systemctl", ["cat", "podman.socket"]) !== "";
  }
  return linesOf(outputOrNothing("podman", ["machine", "list", "--format", "{{.Name}}"])).map((name) => name.replace(/\*$/, "")).includes(podmanMachine);
}

export function useTheMachine(): void {
  if (!machineIsRunning()) {
    run(workstationHost.start.tool, workstationHost.start.args);
  }
  if (workstationHost.kind === "linux" && !linesOf(outputOrNothing("podman", ["system", "connection", "list", "--format", "{{.Name}}"])).includes(workstationHost.connection)) {
    quietly("podman", ["system", "connection", "add", workstationHost.connection, `unix://${rootfulPodmanSocket}`]);
  }
  quietly("podman", ["system", "connection", "default", workstationHost.connection]);
}

export const inMachine = (shellCommand: string) => outputOf(workstationHost.inMachine(shellCommand));
export const inMachineOrNothing = (shellCommand: string) => outputOrNothingOf(workstationHost.inMachine(shellCommand));

export function inMachineWithStatus(shellCommand: string): { status: number | null; output: string } {
  const command = workstationHost.inMachine(shellCommand);
  const finished = spawnSync(installedTool(command.tool), command.args, { encoding: "utf8", input: command.input });
  return { status: finished.status, output: `${finished.stdout ?? ""}${finished.stderr ?? ""}` };
}

export const availableMachineMegabytes = () => availableMegabytesOf(inMachineOrNothing("free -m"));

export const containerSocket = () =>
  workstationHost.kind === "linux" ? rootfulPodmanSocket : output("podman", ["machine", "inspect", podmanMachine, "--format", "{{.ConnectionInfo.PodmanSocket.Path}}"]);

export const isWsl = () => isWslOf(process.env.WSL_DISTRO_NAME, existsSync("/proc/sys/fs/binfmt_misc/WSLInterop"));

function windowsDriveFreeGigabytes(): number | undefined {
  const drive = windowsDriveOf(outputOrNothing(windowsPowerShell, localApplicationDataCommand));
  return drive === undefined ? undefined : gigabytesOf(outputOrNothing(windowsPowerShell, freeBytesCommand(drive)));
}

export type DiskReading = (path: string) => { bavail: number; bsize: number };

export function freeGigabytesUnder(path: string, readDisk: DiskReading = statfsSync): number {
  const disk = readDisk(path);
  const ownDisk = Math.floor((disk.bavail * disk.bsize) / 1024 ** 3);
  if (!isWsl()) {
    return ownDisk;
  }
  const windowsDrive = windowsDriveFreeGigabytes();
  return windowsDrive === undefined ? ownDisk : Math.min(ownDisk, windowsDrive);
}
