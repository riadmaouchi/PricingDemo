export type HostKind = "podman-machine" | "linux";

export interface HostCommand {
  readonly tool: string;
  readonly args: readonly string[];
  readonly input?: string;
}

export interface WorkstationHost {
  readonly kind: HostKind;
  readonly machine: string;
  readonly hostName: string;
  readonly connection: string;
  readonly containerHost: string | undefined;
  readonly apiServerReachedThroughLoadBalancerPort: boolean;
  readonly state: HostCommand;
  readonly start: HostCommand;
  isRunning(stateOutput: string): boolean;
  inMachine(shellCommand: string): HostCommand;
}

export const rootfulPodmanSocket = "/run/podman/podman.sock";

export function hostKindOf(platform: string, chosen: string | undefined): HostKind {
  if (chosen === "podman-machine" || chosen === "linux") {
    return chosen;
  }
  if (chosen !== undefined && chosen !== "") {
    throw new Error(`PRICING_WORKSTATION_HOST is ${chosen}; expected podman-machine or linux`);
  }
  return platform === "linux" ? "linux" : "podman-machine";
}

export function hostNameOf(platform: string): string {
  const names: Record<string, string> = { darwin: "macOS", win32: "Windows", linux: "Linux" };
  return names[platform] ?? platform;
}

export function workstationHostOf(kind: HostKind, machine: string, platform: string): WorkstationHost {
  if (kind === "linux") {
    return {
      kind,
      machine,
      hostName: hostNameOf(platform),
      connection: `${machine}-root`,
      containerHost: `unix://${rootfulPodmanSocket}`,
      apiServerReachedThroughLoadBalancerPort: false,
      state: { tool: "systemctl", args: ["is-active", "podman.socket"] },
      start: { tool: "sudo", args: ["systemctl", "start", "podman.socket"] },
      isRunning: (stateOutput) => stateOutput.trim() === "active",
      inMachine: (shellCommand) => ({ tool: "sh", args: ["-s"], input: shellCommand }),
    };
  }
  return {
    kind,
    machine,
    hostName: hostNameOf(platform),
    connection: `${machine}-root`,
    containerHost: undefined,
    apiServerReachedThroughLoadBalancerPort: true,
    state: { tool: "podman", args: ["machine", "inspect", machine, "--format", "{{.State}}"] },
    start: { tool: "podman", args: ["machine", "start", machine] },
    isRunning: (stateOutput) => stateOutput.trim() === "running",
    inMachine: (shellCommand) => ({ tool: "podman", args: ["machine", "ssh", machine, shellCommand] }),
  };
}

export const availableMegabytesOf = (freeOutput: string) => Number(/^Mem:(?:\s+\S+){5}\s+(\d+)/m.exec(freeOutput)?.[1] ?? "0");
