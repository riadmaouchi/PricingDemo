import { type Container, dag, type Directory, ReturnType } from "@dagger.io/dagger";
import { scenariosListed, startupWeightsOf } from "../measuredFigures.js";
import { storyReferencesVerdict } from "../storyReferences.js";
import { groupSummary, lastLines } from "../testReports.js";
import { everyScenarioIsPlayed, listOfScenarios, listOfUnplayedScenarios } from "../unplayedScenarios.js";
import { deskNodeOnDebianImage, playwrightImage } from "./checkTools.js";
import { deskTested } from "./deskTests.js";
import { deskBuild, deskPackagesInstalled, webWorkspace } from "./deskWorkspace.js";
import { keepFigures, keptReports, withKeptFigures } from "./keptReports.js";
import { webImage } from "./imageRecipes.js";
import { nodeImage } from "./imageVersions.js";
import type { Pipeline } from "./pipeline.js";

const k6Image = "grafana/k6:2.4.0";
let writtenStoryReferences: Directory | undefined;
let storyReferenceDifferences: Directory | undefined;

async function scenariosCounted(workspace: Container): Promise<string> {
  const listed = await workspace.withExec(listOfScenarios).stdout();
  keepFigures([scenariosListed(listed)]);
  return listed;
}

async function pagesWithinTheirBudget(pipeline: Pipeline): Promise<string> {
  const weighed = deskBuild(pipeline).withExec(["npm", "run", "bundle:budget"]);
  const told = await weighed.stdout();
  keepFigures(startupWeightsOf(told));
  return `${told}\n${await weighed.withExec(["npm", "run", "bundle:client-leaks"]).stdout()}`;
}

export async function webChecks(pipeline: Pipeline, testedInQuality = false): Promise<string> {
  const workspace = webWorkspace(pipeline);
  const outcomes = await Promise.all([
    workspace.withExec(["npm", "run", "lint"]).withExec(["npm", "run", "knip"]).withExec(["npx", "stryker", "--version"]).stdout(),
    workspace.withExec(listOfUnplayedScenarios).stdout().then(everyScenarioIsPlayed),
    scenariosCounted(workspace),
    testedInQuality ? "desk tests run by the quality group" : deskTested(pipeline).then((tested) => tested.stdout()),
    pagesWithinTheirBudget(pipeline),
    deskStoryReferences(pipeline),
    deskInRealBrowsers(pipeline),
  ]);
  return outcomes.join("\n");
}

export async function deskInRealBrowsers(pipeline: Pipeline): Promise<string> {
  const tested = deskWithBrowsers(pipeline).withExec(["npm", "run", "test:browser"], { expect: ReturnType.Any });
  const output = await tested.stdout();
  if ((await tested.exitCode()) !== 0) {
    throw new Error(`desk tests in real browsers failed:\n${lastLines(output, 60)}`);
  }
  return output;
}

export function deskWithBrowsers(pipeline: Pipeline): Container {
  const deskNode = dag.container().from(deskNodeOnDebianImage);
  return dag
    .container()
    .from(playwrightImage)
    .withDirectory("/usr/local/lib/node_modules/npm", deskNode.directory("/usr/local/lib/node_modules/npm"))
    .withFile("/usr/local/bin/node", deskNode.file("/usr/local/bin/node"))
    .withExec(["ln", "-sf", "/usr/local/lib/node_modules/npm/bin/npm-cli.js", "/usr/local/bin/npm"])
    .withExec(["ln", "-sf", "/usr/local/lib/node_modules/npm/bin/npx-cli.js", "/usr/local/bin/npx"])
    .withMountedCache("/root/.npm", dag.cacheVolume("npm-cache"))
    .withDirectory("/web", pipeline.source.directory("web"), { exclude: ["node_modules", "dist", "storybook-static", "test-results"] })
    .withWorkdir("/web")
    .withExec(deskPackagesInstalled);
}

export async function deskStoryReferences(pipeline: Pipeline): Promise<string> {
  const photographed = deskWithBrowsers(pipeline)
    .withExec(["npm", "run", "build-storybook"])
    .withExec(["sh", "-c", "mkdir -p stories-visual/references && ls stories-visual/references > /web/references-before.txt"])
    .withExec(["npx", "playwright", "test", "-c", "playwright.stories.config.ts", "--update-snapshots=missing"], { expect: ReturnType.Any });
  const exitCode = await photographed.exitCode();
  const output = (await photographed.stdout()).slice(-4000);
  const before = (await photographed.file("/web/references-before.txt").contents()).split("\n").filter((name) => name.length > 0);
  const verdict = storyReferencesVerdict(before, await photographed.directory("/web/stories-visual/references").entries(), exitCode, output);
  if (verdict.written.length > 0) {
    writtenStoryReferences = photographed.directory("/web/stories-visual/references");
  }
  if (exitCode !== 0) {
    storyReferenceDifferences = photographed.directory("/web/test-results");
  }
  if (!verdict.passed) {
    throw new Error(verdict.message);
  }
  return verdict.message;
}

export async function deskChecks(pipeline: Pipeline, testedInQuality = false): Promise<Directory> {
  let reports = dag.directory();
  let passed = true;
  let detail = "";
  try {
    await Promise.all([webChecks(pipeline, testedInQuality), webSecurityHeaders(pipeline)]);
  } catch (deskError) {
    passed = false;
    detail = deskError instanceof Error ? deskError.message : String(deskError);
  }
  const testReports = testedInQuality
    ? undefined
    : await deskTested(pipeline)
        .then((tested) => tested.directory("/web/test-reports").sync())
        .catch(() => undefined);
  if (testReports) {
    reports = reports.withDirectory("desk-tests", testReports);
  }
  if (writtenStoryReferences) {
    reports = reports.withDirectory("story-references", writtenStoryReferences);
  }
  if (storyReferenceDifferences) {
    reports = reports.withDirectory("story-differences", storyReferenceDifferences);
  }
  return withKeptFigures(reports).withNewFile("verdict", passed ? "passed" : "failed").withNewFile("summary.md", groupSummary("desk", passed, detail, [], [], keptReports.notes));
}

export function webSecurityHeaders(pipeline: Pipeline): Promise<string> {
  return dag
    .container()
    .from(nodeImage)
    .withServiceBinding("desk", webImage(pipeline).asService({ useEntrypoint: true }))
    .withFile("/check-security-headers.mjs", pipeline.source.file("web/scripts/check-security-headers.mjs"))
    .withExec(["node", "/check-security-headers.mjs", "http://desk:8080"])
    .stdout();
}

export function deskLoad(pipeline: Pipeline, deskUrl: string, traders = 50, holdSeconds = 120, rampSeconds = 60): Promise<string> {
  return dag
    .container()
    .from(k6Image)
    .withDirectory("/load", pipeline.source.directory("web/load"))
    .withEnvVariable("DESK_URL", deskUrl)
    .withEnvVariable("TRADERS", String(traders))
    .withEnvVariable("HOLD_SECONDS", String(holdSeconds))
    .withEnvVariable("RAMP_SECONDS", String(rampSeconds))
    .withExec(["k6", "run", "--quiet", "/load/deskTraders.ts"])
    .stdout();
}
