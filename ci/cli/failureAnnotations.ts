import { readFileSync } from "node:fs";
import { annotationsOfTrx, trxFilesUnder, workflowCommandOf } from "../src/failureAnnotations.ts";

const reportsDirectory = "ci-reports";
const mostAnnotations = 50;

const annotations = trxFilesUnder(reportsDirectory).flatMap((path) => annotationsOfTrx(readFileSync(path, "utf8"))).slice(0, mostAnnotations);
for (const annotation of annotations) {
  console.log(workflowCommandOf(annotation));
}
