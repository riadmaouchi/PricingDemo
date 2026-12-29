import { ordinal } from "./workspacePaths.ts";

export const memoryGrowth = 1.15;
export const memorySlackMebibytes = 16;
export const cpuGrowth = 1.5;
export const cpuSlackCores = 0.05;
export const followedContainers = new Set(["market-data-feeder", "pricing-silo", "quoting-silo", "gateway", "instruments-api", "pricing-parameters-api", "positions-api", "request-history-api", "market-history-recorder", "trader-agent-api", "market-news-api", "token-ledger-api", "quoting-backtester", "web"]);

export type Sample = ReadonlyMap<string, { cores: number; mebibytes: number }>;
export type Footprint = Record<string, { cores: number; mebibytes: number }>;

const rounded = (value: number, digits: number) => Math.round(value * 10 ** digits) / 10 ** digits;
const decimal = (value: number) => (Number.isInteger(value) ? value.toFixed(1) : `${value}`);

interface ContainerStat {
  attributes: { metadata: { name: string } };
  cpu?: { usageNanoCores?: { value?: string | number } };
  memory?: { workingSetBytes?: { value?: string | number } };
}

export function sampleOf(statsOfEveryNode: readonly { stats?: ContainerStat[] }[]): Sample {
  const measured = new Map<string, { cores: number; mebibytes: number }>();
  for (const stat of statsOfEveryNode.flatMap((node) => node.stats ?? [])) {
    const name = stat.attributes.metadata.name;
    if (followedContainers.has(name)) {
      const previous = measured.get(name) ?? { cores: 0, mebibytes: 0 };
      measured.set(name, { cores: previous.cores + Number(stat.cpu?.usageNanoCores?.value ?? 0) / 1e9, mebibytes: previous.mebibytes + Number(stat.memory?.workingSetBytes?.value ?? 0) / 2 ** 20 });
    }
  }
  return measured;
}

export function footprintOf(samples: readonly Sample[]): Footprint {
  const names = [...new Set(samples.flatMap((sample) => [...sample.keys()]))].sort(ordinal);
  return Object.fromEntries(
    names.map((name) => {
      const usages = samples.flatMap((sample) => {
        const usage = sample.get(name);
        return usage ? [usage] : [];
      });
      const mean = (pick: (usage: { cores: number; mebibytes: number }) => number) => usages.reduce((total, usage) => total + pick(usage), 0) / usages.length;
      return [name, { cores: rounded(mean((usage) => usage.cores), 3), mebibytes: rounded(mean((usage) => usage.mebibytes), 1) }];
    }),
  );
}

export function footprintOverspent(budget: Footprint, measured: Footprint): string[] {
  const findings: string[] = [];
  for (const [name, usage] of Object.entries(measured)) {
    const budgeted = budget[name];
    if (budgeted === undefined) {
      findings.push(`${name}: no footprint budget yet (${decimal(usage.mebibytes)} MiB, ${decimal(usage.cores)} core); record it with --record`);
      continue;
    }
    const memoryCeiling = budgeted.mebibytes * memoryGrowth + memorySlackMebibytes;
    const cpuCeiling = budgeted.cores * cpuGrowth + cpuSlackCores;
    if (usage.mebibytes > memoryCeiling) {
      findings.push(`${name}: ${decimal(usage.mebibytes)} MiB at rest, budget ${decimal(budgeted.mebibytes)} MiB (ceiling ${memoryCeiling.toFixed(1)})`);
    }
    if (usage.cores > cpuCeiling) {
      findings.push(`${name}: ${decimal(usage.cores)} core at rest, budget ${decimal(budgeted.cores)} core (ceiling ${cpuCeiling.toFixed(3)})`);
    }
  }
  for (const name of Object.keys(budget).filter((budgeted) => !(budgeted in measured)).sort(ordinal)) {
    findings.push(`${name}: budgeted but not running`);
  }
  return findings;
}

export interface CapacityMeasurement {
  listings: number;
  instruments: number;
  feeder: { cores_per_replica: number; mebibytes_per_replica: number; fixed_mebibytes: number };
  silo: { cores: number; mebibytes: number; fixed_mebibytes: number };
}

const perUnit = (measuredTotal: number, fixed: number, units: number) => Math.max(measuredTotal - fixed, 0) / units;

export function capacityProjection(measurement: CapacityMeasurement, instruments: number, listingsPerInstrument: number, feederPairs: number) {
  const { feeder, silo } = measurement;
  const listings = instruments * listingsPerInstrument;
  const listingsPerPair = listings / feederPairs;
  const siloCoresPerInstrument = perUnit(silo.cores, 0, measurement.instruments);
  return {
    instruments,
    listings: Math.round(listings),
    feeder_replicas: 2 * feederPairs,
    cores_per_feeder: rounded(listingsPerPair * perUnit(feeder.cores_per_replica, 0, measurement.listings), 2),
    gibibytes_per_feeder: rounded((feeder.fixed_mebibytes + listingsPerPair * perUnit(feeder.mebibytes_per_replica, feeder.fixed_mebibytes, measurement.listings)) / 1024, 2),
    silo_cores: rounded(instruments * siloCoresPerInstrument, 1),
    silo_gibibytes: rounded((silo.fixed_mebibytes + instruments * perUnit(silo.mebibytes, silo.fixed_mebibytes, measurement.instruments)) / 1024, 1),
    silos_at_4_cores: Math.ceil((instruments * siloCoresPerInstrument) / 4),
  };
}
