import { cpSync, existsSync, mkdirSync, readdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { contextOf, displayNameOf, livingDocumentation, resultsOfJUnit, resultsOfTrx, type TestResult, tallyOf } from "../src/livingDocumentation.ts";
import { type MutationTally, mutationBadge, mutationScoreOf, mutationScoresByContext, mutationTallyOf, rulesBadge } from "../src/projectBadges.ts";
import { emptyHistory } from "../src/qualityHistory.ts";
import { decisionsIndexPageOf, decisionsOf, picturesDirectory, pitfallsIn, publishedDocumentsOf, type SiteFigures, sitePageOf, titleAndBodyOf } from "../src/projectSite.ts";

const [reportsDirectory = "test-reports", siteDirectory = "site", commit = "main", repository = "riadmaouchi/PricingDemo", base = "/PricingDemo/"] = process.argv.slice(2);
const repositoryRoot = join(import.meta.dirname, "..", "..");

const filesIn = (directory: string, extension: string) =>
  existsSync(directory) ? readdirSync(directory, { recursive: true, encoding: "utf8" }).filter((path) => path.endsWith(extension)) : [];
const readJson = (path: string) => JSON.parse(readFileSync(path, "utf8"));
const write = (path: string, content: string) => {
  mkdirSync(dirname(path), { recursive: true });
  writeFileSync(path, content);
};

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
  ...filesIn(mutationReports, "mutation-report.json").map((path) => mutationTallyOf(path.split("/")[0] ?? path, readJson(join(mutationReports, path)))),
  ...(existsSync(deskMutationReport) ? [mutationTallyOf("Desk", readJson(deskMutationReport))] : []),
];
const mutationScore = mutationScoreOf(mutationTallies);
const usualMutationFloor = 80;
const mutationTargets: { project: string; breakAt?: number }[] = readJson(join(repositoryRoot, "ci", "mutation-targets.json"));
const mutationFloorOf = (project: string) => mutationTargets.find((target) => target.project === project)?.breakAt ?? usualMutationFloor;
const mutationByContext = mutationScoresByContext(mutationTallies, contextOf);

const docsFiles = readdirSync(join(repositoryRoot, "docs"), { recursive: true, encoding: "utf8" }).map((path) => `docs/${path}`);
const documents = publishedDocumentsOf(docsFiles);
const location = { base, repository, commit };
const contentDirectory = join(siteDirectory, "src", "content", "docs");
for (const section of ["guides", "decisions"]) {
  rmSync(join(contentDirectory, section), { recursive: true, force: true });
}
const titleOf = (source: string) => titleAndBodyOf(readFileSync(join(repositoryRoot, source), "utf8")).title;
const decisions = decisionsOf(documents, titleOf);
for (const document of documents) {
  const markdown = readFileSync(join(repositoryRoot, document.source), "utf8");
  if (document.route === "decisions") {
    write(join(contentDirectory, "decisions", "index.md"), decisionsIndexPageOf(markdown, decisions, location));
  } else {
    write(join(contentDirectory, `${document.route}.md`), sitePageOf(markdown, document, documents, location));
  }
}
const publishedPictures = join(siteDirectory, "public", "images");
rmSync(publishedPictures, { recursive: true, force: true });
cpSync(join(repositoryRoot, picturesDirectory), publishedPictures, { recursive: true });
const tally = tallyOf(contexts);
const stageBudgets: Record<string, number> = readJson(join(repositoryRoot, "ci", "stage-budget.json"));
const allocationBudgets: Record<string, number> = readJson(join(repositoryRoot, "benchmarks", "allocation-budget.json"));
const figures: SiteFigures = {
  rules: tally.rules,
  brokenRules: tally.failed,
  contexts: contexts.length,
  mutationScore,
  decisions: decisions.length,
  pitfalls: pitfallsIn(readFileSync(join(repositoryRoot, "docs", "pitfalls.md"), "utf8")),
  benchmarks: Object.keys(allocationBudgets).length,
  checkGroups: Object.keys(stageBudgets).length,
};

const dataDirectory = join(siteDirectory, "src", "data");
const site = {
  commit,
  repository,
  generatedAt: `${new Date().toISOString().slice(0, 16).replace("T", " ")} UTC`,
  figures,
};
write(join(dataDirectory, "site.json"), `${JSON.stringify(site, null, 2)}\n`);
write(
  join(dataDirectory, "rules.json"),
  `${JSON.stringify(
    contexts.map((context) => ({ ...context, displayName: displayNameOf(context.name), tally: tallyOf([context]), mutationScore: mutationByContext[context.name] ?? null })),
    null,
    2,
  )}\n`,
);
write(
  join(dataDirectory, "quality.json"),
  `${JSON.stringify(
    {
      mutation: mutationTallies
        .map((mutation) => ({
          ...mutation,
          project: mutation.project.replace(/\.csproj$/, ""),
          score: mutationScoreOf([mutation]),
          floor: mutationFloorOf(mutation.project),
        }))
        .sort((left, right) => left.project.localeCompare(right.project)),
      stageBudgets,
      allocationBudgets: Object.entries(allocationBudgets)
        .map(([benchmark, bytes]) => ({ benchmark, bytes }))
        .sort((left, right) => left.benchmark.localeCompare(right.benchmark)),
      decisions,
    },
    null,
    2,
  )}\n`,
);
write(join(dataDirectory, "history.json"), `${JSON.stringify(emptyHistory)}\n`);
const badgesDirectory = join(siteDirectory, "public", "badges");
write(join(badgesDirectory, "rules.json"), `${JSON.stringify(rulesBadge(tally.rules, tally.failed))}\n`);
if (mutationScore !== null) {
  write(join(badgesDirectory, "mutation.json"), `${JSON.stringify(mutationBadge(mutationScore))}\n`);
}
console.log(
  `project site: ${documents.length} pages from docs, ${tally.rules} rules in ${contexts.length} contexts (${tally.failed} broken), mutation ${mutationScore ?? "not measured"}, ${decisions.length} decisions`,
);
