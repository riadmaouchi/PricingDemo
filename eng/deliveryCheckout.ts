import { join } from "node:path";

export interface DeliveryCheckout {
  directory: string;
  commit: string;
  linkedState: { link: string; target: string };
}

export function deliveryCheckoutOf(repositoryRoot: string, temporaryDirectory: string, commit: string): DeliveryCheckout {
  if (!/^[0-9a-f]{7,40}$/.test(commit)) {
    throw new Error(`Not a commit to deliver: ${commit}`);
  }
  const directory = join(temporaryDirectory, "pricing-delivery", commit);
  return { directory, commit, linkedState: { link: join(directory, ".local"), target: join(repositoryRoot, ".local") } };
}

export function worktreeAddArguments(repositoryRoot: string, checkout: DeliveryCheckout): string[] {
  return ["-C", repositoryRoot, "worktree", "add", "--detach", "--force", checkout.directory, checkout.commit];
}

export function worktreeRemoveArguments(repositoryRoot: string, checkout: DeliveryCheckout): string[] {
  return ["-C", repositoryRoot, "worktree", "remove", "--force", checkout.directory];
}

export const referenceListArguments = (repositoryRoot: string) => [
  "-C",
  repositoryRoot,
  "for-each-ref",
  "--format=%(refname:short) %(objectname) %(*objectname)",
  "refs/heads",
  "refs/remotes",
  "refs/tags",
];

export function referencesOf(forEachRefOutput: string, headCommit: string): Map<string, string> {
  const references = new Map<string, string>([["HEAD", headCommit]]);
  for (const line of forEachRefOutput.split("\n")) {
    const [name, object, peeledCommit] = line.trim().split(" ");
    if (name && object) {
      references.set(name, peeledCommit || object);
    }
  }
  return references;
}

export function deliveredCommitOf(argument: string | undefined, references: ReadonlyMap<string, string>, commits: readonly string[]): string {
  const named = references.get(argument ?? "HEAD");
  if (named !== undefined) {
    return named;
  }
  const matching = argument !== undefined && /^[0-9a-f]{7,40}$/.test(argument) ? commits.filter((commit) => commit.startsWith(argument)) : [];
  if (matching.length !== 1 || matching[0] === undefined) {
    throw new Error(`Not a branch, tag or commit of this repository to deliver: ${JSON.stringify(argument)}`);
  }
  return matching[0];
}
