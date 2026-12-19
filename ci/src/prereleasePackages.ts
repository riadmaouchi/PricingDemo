export type PrereleasePackage = { id: string; version: string };

const propertyPattern = /<(?<name>[A-Za-z]+Version)>(?<value>[^<]+)<\/\k<name>>/g;
const packagePattern = /<PackageVersion\s+Include="(?<id>[^"]+)"\s+Version="(?<version>[^"]+)"\s*\/>/g;

export function prereleasePackagesOf(packagesProps: string): PrereleasePackage[] {
  const properties = new Map([...packagesProps.matchAll(propertyPattern)].map((match) => [match.groups?.name ?? "", match.groups?.value ?? ""]));
  return [...packagesProps.matchAll(packagePattern)]
    .map((match) => ({
      id: match.groups?.id ?? "",
      version: (match.groups?.version ?? "").replace(/\$\((?<name>[A-Za-z]+)\)/g, (_, name: string) => properties.get(name) ?? ""),
    }))
    .filter((dependency) => dependency.version.includes("-"));
}

function releaseOf(version: string): number[] {
  return version.split("-")[0]?.split(".").map(Number) ?? [];
}

function isAtLeast(candidate: number[], floor: number[]): boolean {
  for (let index = 0; index < Math.max(candidate.length, floor.length); index++) {
    const difference = (candidate[index] ?? 0) - (floor[index] ?? 0);
    if (difference !== 0) {
      return difference > 0;
    }
  }
  return true;
}

export function stableReleaseOf(dependency: PrereleasePackage, publishedVersions: readonly string[]): string | null {
  const floor = releaseOf(dependency.version);
  const stable = publishedVersions.filter((version) => !version.includes("-") && isAtLeast(releaseOf(version), floor));
  return stable.at(-1) ?? null;
}

const pinnedOf = (entry: { dependency: PrereleasePackage }) => `${entry.dependency.id} ${entry.dependency.version}`;

export function prereleaseVerdict(released: readonly { dependency: PrereleasePackage; stable: string | null }[]): { passed: boolean; report: string } {
  const movable = released.filter((entry) => entry.stable !== null);
  if (movable.length === 0) {
    const waiting = released.map(pinnedOf).join(", ") || "any prerelease package";
    return { passed: true, report: `no stable release yet for ${waiting}` };
  }
  return {
    passed: false,
    report: `stable release available, move to it (decision 0029): ${movable.map((entry) => pinnedOf(entry) + " -> " + entry.stable).join(", ")}`,
  };
}
