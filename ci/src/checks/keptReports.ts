import { type Directory, type File } from "@dagger.io/dagger";
import { type FlakyTests } from "../testReports.js";

export const keptReports: {
  tests: { name: string; directory: Directory }[];
  others: { name: string; directory: Directory }[];
  sarif: { name: string; file: File }[];
  flaky: FlakyTests[];
  notes: string[];
} = { tests: [], others: [], sarif: [], flaky: [], notes: [] };

export function forgetReports(): void {
  for (const reports of Object.values(keptReports)) {
    reports.length = 0;
  }
}
