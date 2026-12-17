export interface TaskCommand {
  readonly tool: string;
  readonly args: readonly string[];
}

export type DaggerTask = "integration-tests" | "check-group";

export function daggerCallOf(task: DaggerTask, choice: string | undefined): string[] {
  if (task === "integration-tests") {
    return ["call", "integration-tests", "--with-own-docker-engine", `--only-project=${choice ?? ""}`];
  }
  if (choice === undefined || choice === "") {
    throw new Error("name the check group to run, for example mise run ci:group static");
  }
  return ["call", "check-group", `--group=${choice}`, "--desk-mutation=false"];
}

export function keptAwake(platform: string, command: TaskCommand): TaskCommand {
  return platform === "darwin" ? { tool: "caffeinate", args: ["-s", "-i", command.tool, ...command.args] } : command;
}

export function clusterApiUpgradeCommands(apply: boolean): TaskCommand[] {
  const plan = { tool: "clusterctl", args: ["upgrade", "plan"] };
  return apply ? [plan, { tool: "clusterctl", args: ["upgrade", "apply", "--contract", "v1beta2"] }] : [plan];
}
