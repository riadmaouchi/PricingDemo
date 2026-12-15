import { tmpdir } from "node:os";
import { resolve, sep } from "node:path";

export function confinedPath(candidate: string, roots: readonly string[] = [process.cwd(), tmpdir()]): string {
  const resolved = resolve(candidate);
  const confined = roots.map((root) => resolve(root)).some((root) => resolved === root || resolved.startsWith(`${root}${sep}`));
  if (!confined) {
    throw new Error(`${candidate} is outside the working directory and the temporary directory`);
  }
  return resolved;
}

export function ordinal(left: string, right: string): number {
  if (left === right) {
    return 0;
  }
  return left < right ? -1 : 1;
}
