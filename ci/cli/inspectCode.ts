import { readFileSync, writeFileSync } from "node:fs";
import { findingsByFile, totalOf, verdictOf } from "../src/codeInspection.ts";

const [reportFile, baselineFile, mode] = process.argv.slice(2);
const found = findingsByFile(JSON.parse(readFileSync(reportFile, "utf8")));
if (mode === "--record") {
  writeFileSync(baselineFile, `${JSON.stringify(found, null, 2)}\n`);
  console.log(`baseline recorded: ${totalOf(found)} finding(s) in ${Object.keys(found).length} file(s)`);
} else {
  const verdict = verdictOf(JSON.parse(readFileSync(baselineFile, "utf8")), found);
  console.log(verdict.lines.join("\n"));
  process.exitCode = verdict.passed ? 0 : 1;
}
