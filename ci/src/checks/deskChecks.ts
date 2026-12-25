import { type Container, dag, type Directory, ReturnType } from "@dagger.io/dagger";
import { storyReferencesVerdict } from "../storyReferences.js";
import { deskFilesToRerun, failedDeskTestsOf, flakyLogLines, groupSummary, lastLines } from "../testReports.js";
import { deskNodeOnDebianImage, parallelTestProcesses, playwrightImage } from "./checkTools.js";
import { deskBuild, deskPackagesInstalled, webWorkspace } from "./deskWorkspace.js";
import { webImage } from "./imageRecipes.js";
import { nodeImage } from "./imageVersions.js";
import { keptReports } from "./keptReports.js";
import type { Pipeline } from "./pipeline.js";

const k6Image = "grafana/k6:2.4.0";
let deskTestedOnce: Promise<Container> | undefined;
let writtenStoryReferences: Directory | undefined;
let storyReferenceDifferences: Directory | undefined;
const mutationFailureOf = (output: string) =>
  output.split("\n").filter((line) => /mutation score|breaking threshold/i.test(line)).slice(-2).join("\n") || "desk mutation failed";

export function deskTested(pipeline: Pipeline): Promise<Container> {
  deskTestedOnce ??= deskTestedRerunningFailures(pipeline);
  return deskTestedOnce;
}

export async function deskTestedRerunningFailures(pipeline: Pipeline): Promise<Container> {
  const tested = webWorkspace(pipeline).withExec(
    ["npm", "test", "--", "--reporter=default", "--reporter=junit", "--outputFile.junit=/web/test-reports/desk.xml", "--reporter=json", "--outputFile.json=/web/test-reports/desk.json"],
    { expect: ReturnType.Any },
  );
  if ((await tested.exitCode()) === 0) {
    return tested;
  }
  const failed = failedDeskTestsOf(await tested.file("/web/test-reports/desk.json").contents().catch(() => ""));
  const files = deskFilesToRerun(failed);
  if (files.length > 0) {
    const rerun = tested.withExec(["npx", "vitest", "run", ...files, "--reporter=default"], { expect: ReturnType.Any });
    if ((await rerun.exitCode()) === 0) {
      const flaky = { name: "desk", tests: failed.map((test) => `${test.file} > ${test.test}`) };
      keptReports.flaky.push(flaky);
      console.log(flakyLogLines([flaky]).join("\n"));
      const flakyList = flaky.tests.map((test) => "- " + test).join("\n");
      throw new Error(`desk has flaky tests (failed, then passed when their files were rerun):\n${flakyList}`);
    }
  }
  throw new Error(`desk tests failed:\n${lastLines(await tested.stdout(), 60)}`);
}

export async function webChecks(pipeline: Pipeline): Promise<string> {
  const workspace = webWorkspace(pipeline);
  const outcomes = await Promise.all([
    workspace.withExec(["npm", "run", "lint"]).withExec(["npm", "run", "knip"]).stdout(),
    deskTested(pipeline).then((tested) => tested.stdout()),
    deskBuild(pipeline).withExec(["npm", "run", "bundle:budget"]).withExec(["npm", "run", "bundle:client-leaks"]).stdout(),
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

export function webMutationTests(pipeline: Pipeline, baseline?: Directory, mutatedFiles = "*"): Directory {
  return webMutationRun(pipeline, baseline, mutatedFiles, ReturnType.Success).directory("/web/reports");
}

export function webMutationRun(pipeline: Pipeline, baseline: Directory | undefined, mutatedFiles: string, expect: ReturnType): Container {
  const workspace = baseline
    ? webWorkspace(pipeline).withDirectory("/web/reports", baseline, { include: ["stryker-incremental.json"] })
    : webWorkspace(pipeline);
  const onlyChangedFiles = mutatedFiles === "*" ? [] : ["--mutate", mutatedFiles, "--ignoreStatic"];
  return workspace.withExec(["npm", "run", "test:mutation", "--", "--concurrency", `${parallelTestProcesses}`, ...onlyChangedFiles], { expect });
}

export async function deskChecks(pipeline: Pipeline, baseline: Directory, mutates = true, mutatedFiles = "*"): Promise<Directory> {
  let reports = dag.directory();
  let passed = true;
  let detail = "";
  try {
    const checked = await deskCheckedReports(pipeline, baseline, mutates, mutatedFiles);
    reports = checked.reports;
    if (checked.mutationFailure) {
      passed = false;
      detail = checked.mutationFailure;
    }
  } catch (deskError) {
    passed = false;
    detail = deskError instanceof Error ? deskError.message : String(deskError);
    const testReports = await deskTested(pipeline)
      .then((tested) => tested.directory("/web/test-reports").sync())
      .catch(() => undefined);
    if (testReports) {
      reports = reports.withDirectory("desk-tests", testReports);
    }
  }
  if (writtenStoryReferences) {
    reports = reports.withDirectory("story-references", writtenStoryReferences);
  }
  if (storyReferenceDifferences) {
    reports = reports.withDirectory("story-differences", storyReferenceDifferences);
  }
  return reports.withNewFile("verdict", passed ? "passed" : "failed").withNewFile("summary.md", groupSummary("desk", passed, detail, []));
}

export async function deskCheckedReports(pipeline: Pipeline, baseline: Directory, mutates: boolean, mutatedFiles: string): Promise<{ reports: Directory; mutationFailure?: string }> {
  const checked = Promise.all([webChecks(pipeline), webSecurityHeaders(pipeline)]);
  checked.catch(() => undefined);
  const testReports = dag.directory().withDirectory("desk-tests", (await deskTested(pipeline)).directory("/web/test-reports"));
  if (!mutates) {
    await checked;
    return { reports: testReports };
  }
  const mutation = webMutationRun(pipeline, baseline, mutatedFiles, ReturnType.Any);
  const [, exitCode] = await Promise.all([checked, mutation.exitCode()]);
  const reports = mutation.directory("/web/reports").withDirectory("desk-tests", testReports.directory("desk-tests"));
  return exitCode === 0 ? { reports } : { reports, mutationFailure: mutationFailureOf(await mutation.stdout()) };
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
