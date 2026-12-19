import { ordinal } from "./workspacePaths.ts";

export const allowedGrowth = 1.1;
export const allowedSlackBytes = 64;

interface BenchmarkReport {
  Benchmarks?: { FullName: string; Memory?: { BytesAllocatedPerOperation?: number } | null }[];
}

export function allocationsOf(reports: readonly BenchmarkReport[]): Map<string, number> {
  const allocations = new Map<string, number>();
  for (const report of reports) {
    for (const benchmark of report.Benchmarks ?? []) {
      const allocated = benchmark.Memory?.BytesAllocatedPerOperation;
      if (allocated !== undefined) {
        allocations.set(benchmark.FullName, allocated);
      }
    }
  }
  return allocations;
}


export function overspent(budget: Readonly<Record<string, number>>, measured: ReadonlyMap<string, number>, everyBudgetMeasured = true): string[] {
  const findings: string[] = [];
  for (const name of [...measured.keys()].sort(ordinal)) {
    const allocated = measured.get(name) ?? 0;
    const budgeted = budget[name];
    if (budgeted === undefined) {
      findings.push(`${name}: no allocation budget yet (${allocated.toFixed(0)} B/op); record it with --record`);
      continue;
    }
    const ceiling = budgeted * allowedGrowth + allowedSlackBytes;
    if (allocated > ceiling) {
      findings.push(`${name}: allocates ${allocated.toFixed(0)} B/op, budget ${budgeted.toFixed(0)} B/op (ceiling ${ceiling.toFixed(0)})`);
    }
  }
  for (const name of Object.keys(budget).filter((budgeted) => everyBudgetMeasured && !measured.has(budgeted)).sort(ordinal)) {
    findings.push(`${name}: budgeted but not measured; remove it from the budget or run it`);
  }
  return findings;
}

export function recordedBudget(measured: ReadonlyMap<string, number>): Record<string, number> {
  return Object.fromEntries([...measured.entries()].sort(([left], [right]) => ordinal(left, right)).map(([name, allocated]) => [name, Math.round(allocated)]));
}
