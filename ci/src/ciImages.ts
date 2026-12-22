import { createHash } from "node:crypto";

export interface RepositoryFile {
  path: string;
  content: Uint8Array | string;
}

export interface CiImageInputs {
  name: string;
  roots: readonly string[];
}

export const recipeRoots = ["ci/src", "deploy/base-images"];
export const sharedDotnetBuildInputs = ["Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props", "nuget.config", "global.json"];
export const directoryImageRoots: readonly CiImageInputs[] = [
  { name: "web", roots: ["web"] },
  { name: "keycloak", roots: ["deploy/keycloak"] },
  { name: "postgres-market-history", roots: ["deploy/postgres-market-history"] },
  { name: "dotnet-profiler", roots: ["deploy/profiling"] },
];

const ordinal = (left: string, right: string) => (left < right ? -1 : left > right ? 1 : 0);

export function contentTagOf(files: readonly RepositoryFile[], salt: string): string {
  const digest = createHash("sha256").update(salt).update("\0");
  const byPath = new Map(files.map((file) => [file.path, file.content]));
  for (const path of [...byPath.keys()].sort(ordinal)) {
    digest.update(path).update("\0").update(byPath.get(path) ?? "").update("\0");
  }
  return `c-${digest.digest("hex").slice(0, 16)}`;
}

export function projectClosureOf(projectDirectory: string, referencedDirectoriesOf: (directory: string) => readonly string[]): string[] {
  const seen = new Set<string>();
  const pending = [projectDirectory];
  while (pending.length > 0) {
    const directory = pending.pop() ?? "";
    if (seen.has(directory)) {
      continue;
    }
    seen.add(directory);
    pending.push(...referencedDirectoriesOf(directory));
  }
  return [...seen].sort(ordinal);
}

export function ciImageReferencesText(registry: string, tags: readonly { name: string; tag: string }[]): string {
  return tags.map(({ name, tag }) => `${name}=${registry}/${name}:${tag}`).join(",");
}

export function ciImageReferencesOf(text: string): Map<string, string> {
  const references = new Map<string, string>();
  for (const entry of text.split(",")) {
    const separator = entry.indexOf("=");
    const name = entry.slice(0, separator).trim();
    const reference = entry.slice(separator + 1).trim();
    if (separator > 0 && reference.length > 0) {
      references.set(name, reference);
    }
  }
  return references;
}

export function registryOfReference(reference: string): string {
  return reference.split("/")[0] ?? reference;
}

export function reuseSummaryOf(reused: readonly string[], built: readonly string[]): string {
  const sorted = (names: readonly string[]) => [...names].sort(ordinal).join(", ") || "none";
  return `platform images reused: ${sorted(reused)}; built: ${sorted(built)}`;
}
