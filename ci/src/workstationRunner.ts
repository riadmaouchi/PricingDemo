export const runnerVersion = "2.338.2";
export const runnerArchiveSha256 = "25a065af409ffa317ab4d5a3b614dd15fc9c40f2172bc1b35a1b1258e919a388";
export const runnerLabel = "pricing-workstation";
export const runnerInstances = 2;

export function runnerNames(instances = runnerInstances): string[] {
  return Array.from({ length: instances }, (_, index) => `${runnerLabel}-${index + 1}`);
}

export function runnerArchiveUrl(version = runnerVersion): string {
  return `https://github.com/actions/runner/releases/download/v${version}/actions-runner-osx-arm64-${version}.tar.gz`;
}

export function runnerEnvironment(path: string, home: string): string {
  const toolPaths = [`${home}/.local/share/mise/shims`, "/opt/homebrew/bin", path];
  return [`PATH=${toolPaths.join(":")}`, "DAGGER_NO_NAG=1", "DO_NOT_TRACK=1", ""].join("\n");
}

export type RunnerCommand = "install" | "start" | "stop" | "status" | "remove";

export function runnerCommandOf(argument: string | undefined): RunnerCommand {
  const commands: RunnerCommand[] = ["install", "start", "stop", "status", "remove"];
  if (argument && (commands as string[]).includes(argument)) {
    return argument as RunnerCommand;
  }
  throw new Error(`usage: mise run ci:runner ${commands.join("|")}`);
}
