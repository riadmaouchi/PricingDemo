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
