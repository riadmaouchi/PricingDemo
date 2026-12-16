export const manifestMediaTypes = [
  "application/vnd.oci.image.index.v1+json",
  "application/vnd.oci.image.manifest.v1+json",
  "application/vnd.docker.distribution.manifest.list.v2+json",
  "application/vnd.docker.distribution.manifest.v2+json",
].join(",");

export function deliveredTagsOf(imageTagsFiles: readonly string[]): Set<string> {
  return new Set(imageTagsFiles.flatMap((text) => [...text.matchAll(/^ {2}[A-Za-z]+: (\S+)$/gm)].map((match) => match[1] ?? "")).filter((tag) => tag.length > 0));
}

export function obsoleteBuildTags(tags: readonly string[], kept: ReadonlySet<string>): string[] {
  if (kept.size === 0) {
    return [];
  }
  return tags.filter((tag) => (tag.startsWith("build-") || tag.startsWith("c-")) && !kept.has(tag));
}

export type CacheDecision = "remove-restarting-engine" | "prune-above-cap" | "keep";

export function daggerCacheDecision(restarts: number, cacheGigabytes: number | undefined, capGigabytes: number): CacheDecision {
  if (restarts > 20) {
    return "remove-restarting-engine";
  }
  return (cacheGigabytes ?? 0) > capGigabytes ? "prune-above-cap" : "keep";
}

export function trimOutcome(exitCode: number | null, output: string): string {
  if (exitCode === 0) {
    return output.trim() || "nothing to trim";
  }
  if (/connection refused|handshake failed|connection reset|no such host|timed out/i.test(output)) {
    return `the machine did not answer over SSH (${output.trim().split("\n").at(-1)}): restart it (podman machine stop, then start) and clean again`;
  }
  if (/command not found|No such file/i.test(output)) {
    return "fstrim is not installed in the machine";
  }
  return `fstrim failed: ${output.trim().split("\n").at(-1) ?? ""}`;
}
