import { readdirSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { annotationsOfTrx, workflowCommandOf } from "../src/failureAnnotations.ts";

const reportsDirectory = "ci-reports";
const mostAnnotations = 50;

function trxFilesUnder(directory: string): string[] {
  return readdirSync(directory, { withFileTypes: true }).flatMap((entry) => {
    const path = join(directory, entry.name);
    if (entry.isDirectory()) {
      return trxFilesUnder(path);
    }
    return entry.name.endsWith(".trx") ? [path] : [];
  });
}

const annotations = trxFilesUnder(reportsDirectory).flatMap((path) => annotationsOfTrx(readFileSync(path, "utf8"))).slice(0, mostAnnotations);
for (const annotation of annotations) {
  console.log(workflowCommandOf(annotation));
}
