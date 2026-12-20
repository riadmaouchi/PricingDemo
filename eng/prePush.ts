export type PushedRef = { localRef: string; localSha: string; remoteRef: string; remoteSha: string };

export type QuickCheck = { name: string; command: string; args: string[]; directory: "web" | "repository" };

export const protectedBranch = "refs/heads/main";
const noCommit = /^0+$/;

export function pushedRefsOf(input: string): PushedRef[] {
  return input
    .split("\n")
    .map((line) => line.trim().split(/\s+/))
    .filter((fields) => fields.length === 4)
    .map(([localRef = "", localSha = "", remoteRef = "", remoteSha = ""]) => ({ localRef, localSha, remoteRef, remoteSha }));
}

export function refusalOf(refs: readonly PushedRef[]): string | null {
  return refs.some((ref) => ref.remoteRef === protectedBranch)
    ? "main changes through pull requests only: push a branch and open a pull request"
    : null;
}

export function isDeletion(ref: PushedRef): boolean {
  return noCommit.test(ref.localSha);
}

export function comparedFrom(ref: PushedRef): string | null {
  return noCommit.test(ref.remoteSha) ? null : ref.remoteSha;
}

const deskFile = /^web\/(?!.*\.md$).+\.(ts|tsx|css|json)$/;

export function quickChecksOf(changedFiles: readonly string[]): QuickCheck[] {
  const checks: QuickCheck[] = [];
  if (changedFiles.some((file) => deskFile.test(file))) {
    checks.push(
      { name: "desk lint", command: "web/node_modules/.bin/biome", args: ["check", "--error-on-warnings", "."], directory: "web" },
      { name: "desk types", command: "web/node_modules/.bin/tsc", args: ["-p", "."], directory: "web" },
    );
  }
  const dotnetFiles = changedFiles.filter((file) => file.endsWith(".cs"));
  if (dotnetFiles.length > 0) {
    checks.push({
      name: "C# layout",
      command: "dotnet",
      args: ["format", "whitespace", "PricingDemo.slnx", "--verify-no-changes", "--include", ...dotnetFiles],
      directory: "repository",
    });
  }
  return checks;
}

export function hookScriptOf(commandPath: string): string {
  return `#!/bin/sh\nexec node "${commandPath}" "$@"\n`;
}
