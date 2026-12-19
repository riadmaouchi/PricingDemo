import { existsSync, readdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { parseArgs } from "node:util";
import { allocationsOf, overspent, recordedBudget } from "./benchmarkBudget.ts";

const budgetFile = join(process.cwd(), "benchmarks", "allocation-budget.json");
const resultsDirectory = join(process.cwd(), "BenchmarkDotNet.Artifacts", "results");
const { values } = parseArgs({ options: { record: { type: "boolean", default: false }, "selected-only": { type: "boolean", default: false } } });
const reports = existsSync(resultsDirectory)
  ? readdirSync(resultsDirectory, { recursive: true, encoding: "utf8" })
      .filter((path) => /-report.*\.json$/.test(path))
      .sort()
      .map((path) => JSON.parse(readFileSync(join(resultsDirectory, path), "utf8")))
  : [];
const measured = allocationsOf(reports);
if (measured.size === 0) {
  console.error(`no BenchmarkDotNet JSON report under ${resultsDirectory}`);
  process.exitCode = 1;
} else if (values.record) {
  writeFileSync(budgetFile, `${JSON.stringify(recordedBudget(measured), null, 2)}\n`);
  console.log(`recorded ${measured.size} allocation budgets`);
} else {
  const findings = overspent(JSON.parse(readFileSync(budgetFile, "utf8")), measured, !values["selected-only"]);
  for (const finding of findings) {
    console.error(finding);
  }
  console.log(findings.length === 0 ? `${measured.size} benchmarks within their allocation budget` : `${findings.length} allocation budget finding(s)`);
  process.exitCode = findings.length === 0 ? 0 : 1;
}
