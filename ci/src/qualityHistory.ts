import type { MeasuredFigure } from "./measuredFigures.ts";

export interface DayMeasure {
  day: string;
  value: number;
}

export interface LatestFigure extends MeasuredFigure {
  day: string;
}

export interface RepositoryScore {
  score: number;
  day: string;
}

export interface QualityHistory {
  mutationScore: DayMeasure[];
  coverage: DayMeasure[];
  pullRequestMinutes: DayMeasure[];
  cockpitKilobytes: DayMeasure[];
  latestFigures: LatestFigure[];
  repositoryScore: RepositoryScore | null;
}

export interface FinishedRun {
  startedAt: string;
  endedAt: string;
}

export const emptyHistory: QualityHistory = { mutationScore: [], coverage: [], pullRequestMinutes: [], cockpitKilobytes: [], latestFigures: [], repositoryScore: null };

const dayOf = (instant: string) => instant.slice(0, 10);
const oldestFirst = (left: DayMeasure, right: DayMeasure) => left.day.localeCompare(right.day);
const roundedToTenth = (value: number) => Math.round(value * 10) / 10;

export function withMeasureOf(day: string, value: number | null, history: readonly DayMeasure[]): DayMeasure[] {
  const otherDays = history.filter((measure) => measure.day !== day);
  return value === null ? [...history].sort(oldestFirst) : [...otherDays, { day, value }].sort(oldestFirst);
}

export function lastMeasureOfEachDay(measures: readonly { date: string; value?: string }[]): DayMeasure[] {
  const byDay = new Map<string, number>();
  for (const { date, value } of [...measures].sort((left, right) => Date.parse(left.date) - Date.parse(right.date))) {
    if (value !== undefined) {
      byDay.set(dayOf(date), Number(value));
    }
  }
  return [...byDay].map(([day, value]) => ({ day, value })).sort(oldestFirst);
}

export function medianMinutesOfEachDay(runs: readonly FinishedRun[], medianOf: (minutes: number[]) => number): DayMeasure[] {
  const byDay = new Map<string, number[]>();
  for (const { startedAt, endedAt } of runs) {
    const minutes = (Date.parse(endedAt) - Date.parse(startedAt)) / 60_000;
    byDay.set(dayOf(startedAt), [...(byDay.get(dayOf(startedAt)) ?? []), minutes]);
  }
  return [...byDay].map(([day, minutes]) => ({ day, value: roundedToTenth(medianOf(minutes)) })).sort(oldestFirst);
}

export function withFiguresOf(day: string, measured: readonly MeasuredFigure[], kept: readonly LatestFigure[]): LatestFigure[] {
  const measuredKinds = new Set(measured.map(({ kind }) => kind));
  return [...kept.filter(({ kind }) => !measuredKinds.has(kind)), ...measured.map((figure) => ({ ...figure, day }))];
}

export function publishedHistoryIn(answer: { status: number; body: string }): QualityHistory {
  if (answer.status === 404) {
    return emptyHistory;
  }
  if (answer.status !== 200) {
    throw new Error(`the history already published could not be read (${answer.status}): publishing now would lose it`);
  }
  const published = JSON.parse(answer.body) as Partial<QualityHistory>;
  if (!Array.isArray(published.mutationScore)) {
    throw new TypeError("the history already published holds no mutation score: publishing now would lose it");
  }
  return { ...emptyHistory, ...published };
}
