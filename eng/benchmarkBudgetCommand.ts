import { readdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { parseArgs } from "node:util";
import { allocationsOf, overspent, recordedBudget } from "./benchmarkBudget.ts";
import { confinedPath } from "./workspacePaths.ts";

const { values, positionals } = parseArgs({ allowPositionals: true, options: { record: { type: "boolean", default: false } } });
const [resultsArgument, budgetArgument] = positionals;
if (!resultsArgument || !budgetArgument) {
  throw new Error("usage: benchmarkBudgetCommand.ts <BenchmarkDotNet results directory> <budget file> [--record]");
}
const resultsDirectory = confinedPath(resultsArgument);
const budgetFile = confinedPath(budgetArgument);
const reports = readdirSync(resultsDirectory, { recursive: true, encoding: "utf8" })
  .filter((path) => /-report.*\.json$/.test(path))
  .sort()
  .map((path) => JSON.parse(readFileSync(confinedPath(join(resultsDirectory, path)), "utf8")));
const measured = allocationsOf(reports);
if (measured.size === 0) {
  console.error(`no BenchmarkDotNet JSON report under ${resultsDirectory}`);
  process.exitCode = 1;
} else if (values.record) {
  writeFileSync(budgetFile, `${JSON.stringify(recordedBudget(measured), null, 2)}\n`);
  console.log(`recorded ${measured.size} allocation budgets`);
} else {
  const findings = overspent(JSON.parse(readFileSync(budgetFile, "utf8")), measured);
  for (const finding of findings) {
    console.error(finding);
  }
  console.log(findings.length === 0 ? `${measured.size} benchmarks within their allocation budget` : `${findings.length} allocation budget finding(s)`);
  process.exitCode = findings.length === 0 ? 0 : 1;
}
