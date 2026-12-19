import { existsSync, mkdirSync, readdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { contextOf, livingDocumentation, releasesNewestFirst, renderedPage, resultsOfJUnit, resultsOfTrx, type TestResult, tallyOf } from "../src/livingDocumentation.ts";
import { type MutationTally, mutationBadge, mutationScoreOf, mutationScoresByContext, mutationTallyOf, rulesBadge } from "../src/projectBadges.ts";

const [reportsDirectory, outputDirectory, commit, repository, releaseArgument = ""] = process.argv.slice(2);
const release = releasesNewestFirst([releaseArgument])[0] ?? "";

const filesIn = (directory: string, extension: string) =>
  existsSync(directory) ? readdirSync(directory, { recursive: true, encoding: "utf8" }).filter((path) => path.endsWith(extension)) : [];

const dotnetTests = join(reportsDirectory, "tests");
const deskTests = join(reportsDirectory, "desk-tests");
const results: TestResult[] = [
  ...filesIn(dotnetTests, ".trx").flatMap((path) => resultsOfTrx(path.split("/")[0] ?? path, readFileSync(join(dotnetTests, path), "utf8"))),
  ...filesIn(deskTests, ".xml").flatMap((path) => resultsOfJUnit("Desk", readFileSync(join(deskTests, path), "utf8"))),
];
const contexts = livingDocumentation(results);
const mutationReports = join(reportsDirectory, "mutation");
const deskMutationReport = join(reportsDirectory, "stryker-incremental.json");
const mutationTallies: MutationTally[] = [
  ...filesIn(mutationReports, "mutation-report.json").map((path) => mutationTallyOf(path.split("/")[0] ?? path, JSON.parse(readFileSync(join(mutationReports, path), "utf8")))),
  ...(existsSync(deskMutationReport) ? [mutationTallyOf("Desk", JSON.parse(readFileSync(deskMutationReport, "utf8")))] : []),
];
const mutationScore = mutationScoreOf(mutationTallies);
mkdirSync(outputDirectory, { recursive: true });
const releases = releasesNewestFirst([...readdirSync(outputDirectory), ...(release ? [release] : [])].filter((name, index, names) => names.indexOf(name) === index));
const provenance = {
  commit,
  repository,
  generatedAt: `${new Date().toISOString().slice(0, 16).replace("T", " ")} UTC`,
  mutationScores: mutationScoresByContext(mutationTallies, contextOf),
};
const writePage = (directory: string, page: string) => {
  mkdirSync(directory, { recursive: true });
  writeFileSync(join(directory, "index.html"), page);
  writeFileSync(join(directory, "rules.json"), `${JSON.stringify(contexts, null, 2)}\n`);
};
writePage(outputDirectory, renderedPage(contexts, { ...provenance, release: release || undefined, releases }));
if (release) {
  writePage(join(outputDirectory, release), renderedPage(contexts, { ...provenance, release }));
}
const tally = tallyOf(contexts);
mkdirSync(join(outputDirectory, "badges"), { recursive: true });
writeFileSync(join(outputDirectory, "badges", "rules.json"), `${JSON.stringify(rulesBadge(tally.rules, tally.failed))}\n`);
if (mutationScore !== null) {
  writeFileSync(join(outputDirectory, "badges", "mutation.json"), `${JSON.stringify(mutationBadge(mutationScore))}\n`);
}
console.log(`living documentation: ${tally.rules} rules in ${contexts.length} contexts, ${tally.failed} broken; mutation score ${mutationScore ?? "not measured"}; ${releases.length} release pages`);
if (tally.rules === 0) {
  process.exitCode = 1;
}
