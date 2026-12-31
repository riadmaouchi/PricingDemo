export interface PodFailure {
  name: string;
  selector: string;
  toleratedGapSeconds: number;
}

export interface ObservedRecovery {
  failure: PodFailure;
  replicas: number;
  interruptionSeconds: number | undefined;
  silenceAtEndSeconds: number | undefined;
  spotIsStale: boolean | undefined;
}

export const podFailures: readonly PodFailure[] = [
  { name: "a pricing silo", selector: "app.kubernetes.io/name=pricing-silo", toleratedGapSeconds: 60 },
  { name: "a gateway", selector: "app.kubernetes.io/name=gateway", toleratedGapSeconds: 15 },
  { name: "a market data feeder", selector: "app.kubernetes.io/name=market-data-feeder", toleratedGapSeconds: 10 },
  { name: "the messaging broker", selector: "app.kubernetes.io/name=nats", toleratedGapSeconds: 20 },
  { name: "the store of the desk state", selector: "app.kubernetes.io/name=desk-state", toleratedGapSeconds: 10 },
  { name: "the instruments database", selector: "cnpg.io/cluster=pricing-platform-instruments-db,cnpg.io/podRole=instance", toleratedGapSeconds: 10 },
];

export function observedRecoveryOf(failure: PodFailure, replicas: number, watchOutput: string): ObservedRecovery {
  const nothingRead = { failure, replicas, interruptionSeconds: undefined, silenceAtEndSeconds: undefined, spotIsStale: undefined };
  const report = watchOutput.split("\n").findLast((line) => line.startsWith("{"));
  if (report === undefined) {
    return nothingRead;
  }
  try {
    const watch = JSON.parse(report) as { longestGapSeconds?: unknown; silenceAtEndSeconds?: unknown; spotIsStale?: unknown };
    return {
      failure,
      replicas,
      interruptionSeconds: typeof watch.longestGapSeconds === "number" ? watch.longestGapSeconds : undefined,
      silenceAtEndSeconds: typeof watch.silenceAtEndSeconds === "number" ? watch.silenceAtEndSeconds : undefined,
      spotIsStale: typeof watch.spotIsStale === "boolean" ? watch.spotIsStale : undefined,
    };
  } catch {
    return nothingRead;
  }
}

export function recoveryProblemOf({ failure, interruptionSeconds, silenceAtEndSeconds, spotIsStale }: ObservedRecovery): string | undefined {
  if (interruptionSeconds === undefined || silenceAtEndSeconds === undefined) {
    return `after losing ${failure.name}, the watch of the chain reported nothing readable`;
  }
  const interruption = Math.max(interruptionSeconds, silenceAtEndSeconds);
  if (interruption > failure.toleratedGapSeconds) {
    return `after losing ${failure.name}, the trader saw no price for ${interruption} s, more than the ${failure.toleratedGapSeconds} s tolerated`;
  }
  return spotIsStale === false ? undefined : `after losing ${failure.name}, the chain ends on a stale or missing spot`;
}

const interruptionTold = (seconds: number | undefined) => (seconds === undefined ? "not measured" : `${seconds} s`);

export function recoveryReport(recoveries: readonly ObservedRecovery[]): string {
  return [
    "| Lost | Pods before | Longest time without a price | Tolerated |",
    "|---|---:|---:|---:|",
    ...recoveries.map(({ failure, replicas, interruptionSeconds }) => `| ${failure.name} | ${replicas} | ${interruptionTold(interruptionSeconds)} | ${failure.toleratedGapSeconds} s |`),
  ].join("\n");
}
