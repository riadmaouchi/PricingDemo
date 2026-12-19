import { readdirSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { annotationsOfTrx, workflowCommandOf } from "../src/failureAnnotations.ts";

const mostAnnotations = 50;

function trxFilesUnder(directory: string): string[] {
  return readdirSync(directory, { withFileTypes: true }).flatMap((entry) => {
    const path = join(directory, entry.name);
    return entry.isDirectory() ? trxFilesUnder(path) : entry.name.endsWith(".trx") ? [path] : [];
  });
}

const reports = process.argv[2] ?? "ci-reports";
const annotations = trxFilesUnder(reports).flatMap((path) => annotationsOfTrx(readFileSync(path, "utf8"))).slice(0, mostAnnotations);
for (const annotation of annotations) {
  console.log(workflowCommandOf(annotation));
}
