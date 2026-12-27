export type LoadPhase = "ramping" | "quiet" | "accompanied";

export type LoadSchedule = { rampSeconds: number; holdSeconds: number; isAccompanied: boolean };

export function companyStartsAfterSeconds({ rampSeconds, holdSeconds }: LoadSchedule): number {
  return rampSeconds + holdSeconds / 2;
}

export function phaseOf(elapsedSeconds: number, schedule: LoadSchedule): LoadPhase {
  if (elapsedSeconds < schedule.rampSeconds) {
    return "ramping";
  }
  return schedule.isAccompanied && elapsedSeconds >= companyStartsAfterSeconds(schedule) ? "accompanied" : "quiet";
}

export function thresholdsPerPhase(
  metric: string,
  threshold: string,
  { isAccompanied }: LoadSchedule,
): Record<string, string[]> {
  const compared: LoadPhase[] = isAccompanied ? ["quiet", "accompanied"] : [];
  return Object.fromEntries(
    [metric, ...compared.map((phase) => `${metric}{phase:${phase}}`)].map((name) => [name, [threshold]]),
  );
}
