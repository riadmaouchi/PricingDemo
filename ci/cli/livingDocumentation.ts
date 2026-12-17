import { existsSync, mkdirSync, readdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { mutationBadge, mutationScoreOf, mutationTallyOf, rulesBadge } from "../src/projectBadges.ts";
import { livingDocumentation, renderedPage, resultsOfJUnit, resultsOfTrx, type TestResult, tallyOf } from "../src/livingDocumentation.ts";

const [reportsDirectory, outputDirectory, commit, repository] = process.argv.slice(2);

const filesIn = (directory: string, extension: string) =>
  existsSync(directory) ? readdirSync(directory, { recursive: true, encoding: "utf8" }).filter((path) => path.endsWith(extension)) : [];

const dotnetTests = join(reportsDirectory, "tests");
const deskTests = join(reportsDirectory, "desk-tests");
const results: TestResult[] = [
  ...filesIn(dotnetTests, ".trx").flatMap((path) => resultsOfTrx(path.split("/")[0] ?? path, readFileSync(join(dotnetTests, path), "utf8"))),
  ...filesIn(deskTests, ".xml").flatMap((path) => resultsOfJUnit("Desk", readFileSync(join(deskTests, path), "utf8"))),
];
const contexts = livingDocumentation(results);
mkdirSync(outputDirectory, { recursive: true });
writeFileSync(join(outputDirectory, "index.html"), renderedPage(contexts, { commit, repository, generatedAt: new Date().toISOString().slice(0, 16).replace("T", " ") + " UTC" }));
writeFileSync(join(outputDirectory, "rules.json"), `${JSON.stringify(contexts, null, 2)}\n`);
const tally = tallyOf(contexts);
const mutationReports = join(reportsDirectory, "mutation");
const mutationScore = mutationScoreOf(
  filesIn(mutationReports, "mutation-report.json").map((path) => mutationTallyOf(path.split("/")[0] ?? path, JSON.parse(readFileSync(join(mutationReports, path), "utf8")))),
);
mkdirSync(join(outputDirectory, "badges"), { recursive: true });
writeFileSync(join(outputDirectory, "badges", "rules.json"), `${JSON.stringify(rulesBadge(tally.rules, tally.failed))}\n`);
if (mutationScore !== null) {
  writeFileSync(join(outputDirectory, "badges", "mutation.json"), `${JSON.stringify(mutationBadge(mutationScore))}\n`);
}
console.log(`living documentation: ${tally.rules} rules in ${contexts.length} contexts, ${tally.failed} broken; mutation score ${mutationScore ?? "not measured"}`);
if (tally.rules === 0) {
  process.exitCode = 1;
}
