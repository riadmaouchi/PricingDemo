export type LoadPhase = "ramping" | "quiet" | "backtests";

export type LoadSchedule = { rampSeconds: number; holdSeconds: number; runsBacktests: boolean };

export function backtestsStartAfterSeconds({ rampSeconds, holdSeconds }: LoadSchedule): number {
  return rampSeconds + holdSeconds / 2;
}

export function phaseOf(elapsedSeconds: number, schedule: LoadSchedule): LoadPhase {
  if (elapsedSeconds < schedule.rampSeconds) {
    return "ramping";
  }
  return schedule.runsBacktests && elapsedSeconds >= backtestsStartAfterSeconds(schedule) ? "backtests" : "quiet";
}

export function thresholdsPerPhase(
  metric: string,
  threshold: string,
  { runsBacktests }: LoadSchedule,
): Record<string, string[]> {
  const compared: LoadPhase[] = runsBacktests ? ["quiet", "backtests"] : [];
  return Object.fromEntries(
    [metric, ...compared.map((phase) => `${metric}{phase:${phase}}`)].map((name) => [name, [threshold]]),
  );
}
