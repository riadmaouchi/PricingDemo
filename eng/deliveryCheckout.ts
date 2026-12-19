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

const gitReference = /^[A-Za-z0-9][A-Za-z0-9._/~^-]{0,199}$/;

export function deliveredReferenceOf(argument: string | undefined): string {
  const reference = argument ?? "HEAD";
  if (!gitReference.test(reference) || reference.includes("..")) {
    throw new Error(`Not a branch, tag or commit to deliver: ${JSON.stringify(reference)}`);
  }
  return reference;
}

