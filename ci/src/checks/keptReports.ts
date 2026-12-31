import { type Directory, type File } from "@dagger.io/dagger";
import { type MeasuredFigure, noteOf } from "../measuredFigures.js";
import { type FlakyTests } from "../testReports.js";

export const keptReports: {
  tests: { name: string; directory: Directory }[];
  others: { name: string; directory: Directory }[];
  sarif: { name: string; file: File }[];
  flaky: FlakyTests[];
  notes: string[];
  figures: MeasuredFigure[];
} = { tests: [], others: [], sarif: [], flaky: [], notes: [], figures: [] };

export function forgetReports(): void {
  for (const reports of Object.values(keptReports)) {
    reports.length = 0;
  }
}

export function keepFigures(measured: readonly MeasuredFigure[]): void {
  keptReports.figures.push(...measured);
  keptReports.notes.push(...measured.map(noteOf));
}

export function withKeptFigures(reports: Directory): Directory {
  return keptReports.figures.length === 0 ? reports : reports.withNewFile("figures.json", `${JSON.stringify(keptReports.figures, null, 2)}\n`);
}
