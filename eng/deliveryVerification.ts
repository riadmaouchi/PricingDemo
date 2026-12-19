export type ChainWatch = {
  snapshots: number;
  deltas: number;
  spot: number | null;
  spotIsStale: boolean | null;
};

export function nearestExpiryOf(expiries: unknown, today: string): string | undefined {
  if (!Array.isArray(expiries)) {
    return undefined;
  }
  return expiries
    .filter((expiry): expiry is string => typeof expiry === "string" && /^\d{4}-\d{2}-\d{2}$/.test(expiry) && expiry >= today)
    .sort((first, second) => first.localeCompare(second))[0];
}

export function chainWatchOf(watchOutput: string): ChainWatch | undefined {
  const lastLine = watchOutput.trim().split("\n").at(-1) ?? "";
  try {
    const parsed = JSON.parse(lastLine) as Partial<ChainWatch>;
    if (typeof parsed.snapshots !== "number" || typeof parsed.deltas !== "number") {
      return undefined;
    }
    return { snapshots: parsed.snapshots, deltas: parsed.deltas, spot: parsed.spot ?? null, spotIsStale: parsed.spotIsStale ?? null };
  } catch {
    return undefined;
  }
}

export function deliveryProblemsOf(watch: ChainWatch | undefined): string[] {
  if (watch === undefined) {
    return ["the option chain watch reported nothing readable"];
  }
  const problems: string[] = [];
  if (watch.snapshots === 0) {
    problems.push("no snapshot of theoretical values reached the trader");
  }
  if (watch.spot === null) {
    problems.push("the chain carries no spot");
  } else if (watch.spotIsStale !== false) {
    problems.push("the spot of the chain is stale");
  }
  return problems;
}

export function servesADevelopmentCertificate(deskUrl: string): boolean {
  const { hostname } = new URL(deskUrl);
  return hostname === "localhost" || hostname === "localtest.me" || hostname.endsWith(".localtest.me");
}

export function chainWatchEnvironmentOf(deskUrl: string): Record<string, string> {
  return servesADevelopmentCertificate(deskUrl) ? { NODE_TLS_REJECT_UNAUTHORIZED: "0", NODE_NO_WARNINGS: "1" } : {};
}
