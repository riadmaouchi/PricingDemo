import { accessSync, constants, statSync } from "node:fs";
import { delimiter, isAbsolute, join } from "node:path";

const writableByOthers = 0o002;

export function trustedDirectories(path: string, isTrusted: (directory: string) => boolean): string[] {
  return path.split(delimiter).filter((directory) => isAbsolute(directory) && isTrusted(directory));
}

function isTrustedDirectory(directory: string): boolean {
  try {
    return (statSync(directory).mode & writableByOthers) === 0;
  } catch {
    return false;
  }
}

function isExecutable(file: string): boolean {
  try {
    accessSync(file, constants.X_OK);
    return statSync(file).isFile();
  } catch {
    return false;
  }
}

export function installedTool(name: string, path = process.env.PATH ?? ""): string {
  if (isAbsolute(name)) {
    return name;
  }
  const found = trustedDirectories(path, isTrustedDirectory)
    .map((directory) => join(directory, name))
    .find(isExecutable);
  if (found === undefined) {
    throw new Error(`${name} is not installed in a directory of PATH that only its owner can write: run it through mise (mise run, mise exec)`);
  }
  return found;
}
