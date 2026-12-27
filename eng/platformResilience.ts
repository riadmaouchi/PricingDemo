import { setTimeout as waitFor } from "node:timers/promises";

export function sessionCookieOf(cookieJar: string): string {
  return cookieJar
    .split("\n")
    .map((line) => (line.startsWith("#HttpOnly_") ? line.slice("#HttpOnly_".length) : line))
    .filter((line) => line.length > 0 && !line.startsWith("#"))
    .map((line) => line.split("\t"))
    .filter((fields) => fields.length === 7 && !(fields[0] ?? "").startsWith("identity."))
    .map((fields) => `${fields[5]}=${fields[6]}`)
    .join("; ");
}

export function experimentDocument(experiments: string, name: string): string | undefined {
  return experiments.split("\n---\n").find((document) => document.includes(`name: ${name}\n`));
}

interface ContainerStats {
  attributes: { labels: Record<string, string> };
  cpu?: { usageNanoCores?: { value?: string | number } } | null;
  memory?: { workingSetBytes?: { value?: string | number } } | null;
}

export function podUsageLines(stats: { stats: ContainerStats[] }): string[] {
  return stats.stats.flatMap((stat) => {
    const pod = stat.attributes.labels["io.kubernetes.pod.name"] ?? "";
    if (!(pod.startsWith("gateway") || pod.startsWith("pricing-silo")) || !stat.attributes.labels["io.kubernetes.container.name"]) {
      return [];
    }
    const cores = Number(stat.cpu?.usageNanoCores?.value ?? 0) / 1e9;
    const megabytes = Math.floor(Number(stat.memory?.workingSetBytes?.value ?? 0) / 2 ** 20);
    return megabytes > 0 ? [`  ${pod.slice(0, 40).padEnd(40)} ${cores.toFixed(2).padStart(5)} core ${String(megabytes).padStart(5)} MB`] : [];
  });
}

export interface StreamObservation {
  startedAt: number;
  endedAt: number;
  lastReceivedAt: number | undefined;
  longestGapMilliseconds: number;
}

export function gapsOf(observation: StreamObservation) {
  const silenceAtEnd = observation.lastReceivedAt === undefined ? Number.POSITIVE_INFINITY : observation.endedAt - observation.lastReceivedAt;
  const longestGap = Math.max(observation.longestGapMilliseconds, observation.lastReceivedAt === undefined ? observation.endedAt - observation.startedAt : 0);
  return { longestGapSeconds: Math.round(longestGap / 100) / 10, silenceAtEndSeconds: Math.round(silenceAtEnd / 100) / 10 };
}

export function streamVerdict(receivedAnything: boolean, gaps: { longestGapSeconds: number; silenceAtEndSeconds: number }, maximumGapSeconds: number | undefined): { exitCode: number; problem?: string } {
  if (!receivedAnything) {
    return { exitCode: 1, problem: "no theoretical values received" };
  }
  if (maximumGapSeconds !== undefined && (gaps.longestGapSeconds > maximumGapSeconds || gaps.silenceAtEndSeconds > maximumGapSeconds)) {
    return { exitCode: 2, problem: `theoretical values interrupted for more than ${maximumGapSeconds} s` };
  }
  return { exitCode: 0 };
}

export async function startedWithin(start: () => Promise<void>, attempts: number, pauseMilliseconds = 1_000): Promise<void> {
  for (let attempt = 1; ; attempt += 1) {
    try {
      return await start();
    } catch (refusal) {
      if (attempt >= attempts) {
        throw refusal;
      }
      await waitFor(pauseMilliseconds);
    }
  }
}
