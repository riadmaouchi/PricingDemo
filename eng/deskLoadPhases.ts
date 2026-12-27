export type LoadSummary = { metrics: Record<string, Record<string, unknown>> };

const comparedMeasures = [
  { metric: "desk_rfs_first_quote", percentile: "p(95)", told: "first quote p95" },
  { metric: "desk_rfs_acceptance", percentile: "p(95)", told: "acceptance p95" },
  { metric: "desk_board_update_gap", percentile: "p(99)", told: "board update gap p99" },
] as const;

export function quotingBeside(company: string, { metrics }: LoadSummary): string[] {
  const measuredIn = (metric: string, phase: string, percentile: string): string => {
    const milliseconds = metrics[`${metric}{phase:${phase}}`]?.[percentile];
    return typeof milliseconds === "number" ? `${Math.round(milliseconds)} ms` : "not measured";
  };
  return comparedMeasures.map(
    ({ metric, percentile, told }) =>
      `${told}: ${measuredIn(metric, "quiet", percentile)} without them, ${measuredIn(metric, "accompanied", percentile)} beside ${company}`,
  );
}
