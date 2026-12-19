export interface ServiceBuilds {
  name: string;
  digests: readonly string[];
}

export function reproducibilityVerdict(builds: readonly ServiceBuilds[]): { passed: boolean; report: string } {
  const differing = builds.filter((build) => new Set(build.digests).size > 1);
  if (differing.length === 0) {
    return { passed: true, report: `${builds.length} service(s) published twice from the same commit with the same content` };
  }
  return {
    passed: false,
    report: [
      "Publishing the same commit twice gave different content (not reproducible):",
      ...differing.map((build) => `- ${build.name}: ${build.digests.join(" / ")}`),
    ].join("\n"),
  };
}
