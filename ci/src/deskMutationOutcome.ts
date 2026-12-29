export function deskMutationCommand(longestMinutes: number, processes: number, onlyChangedFiles: string[]): string[] {
  return ["timeout", "-s", "INT", `${longestMinutes * 60}`, "node", "node_modules/.bin/stryker", "run", "--concurrency", `${processes}`, ...onlyChangedFiles];
}

export function measuredEveryMutant(output: string): boolean {
  return /Final mutation score/i.test(output);
}

export function deskMutationFailure(output: string, longestMinutes: number): string {
  if (/Saved a partial incremental report/.test(output)) {
    return `The desk mutation was stopped after ${longestMinutes} minutes. What it found is kept: the next run goes on from there.`;
  }
  return output.split("\n").filter((line) => /mutation score|breaking threshold/i.test(line)).slice(-2).join("\n") || "desk mutation failed";
}
