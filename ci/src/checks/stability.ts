import { ReturnType } from "@dagger.io/dagger";
import { reproducibilityVerdict } from "../reproducibility.js";
import { inPool } from "../testPool.js";
import { outcomeOfTrx, stabilityReport, unstableTestsOf } from "../testReports.js";
import { parallelTestProcesses } from "./checkTools.js";
import { containerizedServices } from "./containerizedServices.js";
import { coveredTestProjects, testedInPool } from "./dotnetTests.js";
import { compiledWorkspace, dotnetWorkspace } from "./dotnetWorkspace.js";
import { nativeAotSdkImage } from "./imageVersions.js";
import { keptReports } from "./keptReports.js";
import type { Pipeline } from "./pipeline.js";

const parallelPublications = 2;

export async function timeTravelTests(pipeline: Pipeline, daysAhead = 365, onlyProject = ""): Promise<string> {
  const travelling = compiledWorkspace(pipeline).withEnvVariable("PRICING_TESTS_DAYS_AHEAD", `${daysAhead}`);
  const projects = onlyProject ? [onlyProject] : await coveredTestProjects(pipeline);
  const tested = await testedInPool(pipeline, projects.map((project) => ({ project, compiled: travelling })));
  return `${tested.length} test projects passed ${daysAhead} days ahead`;
}

export async function stabilityTests(pipeline: Pipeline, repetitions = 3): Promise<string> {
  const compiled = compiledWorkspace(pipeline);
  const projects = await coveredTestProjects(pipeline);
  const failedTestsPerRepetition: string[][] = [];
  for (let repetition = 1; repetition <= repetitions; repetition++) {
    const outcomes = await inPool(projects, parallelTestProcesses, async (project) => {
      const name = project.split("/").pop() ?? project;
      const resultsDirectory = `/reports/stability/${repetition}/${name}`;
      const tested = compiled.withExec(
        ["dotnet", "test", project, "-c", "Release", "--no-build", "--", "--report-trx", "--report-trx-filename", `${name}.trx`, "--results-directory", resultsDirectory],
        { expect: ReturnType.Any },
      );
      await tested.exitCode();
      keptReports.others.push({ name: `stability/${repetition}/${name}`, directory: tested.directory(resultsDirectory) });
      return outcomeOfTrx(name, await tested.file(`${resultsDirectory}/${name}.trx`).contents().catch(() => ""));
    });
    failedTestsPerRepetition.push(outcomes.flatMap((outcome) => outcome.failedTests.map((test) => `${outcome.name}: ${test}`)));
  }
  const unstable = unstableTestsOf(failedTestsPerRepetition);
  const alwaysFailing = [...new Set(failedTestsPerRepetition.flat())].filter((test) => failedTestsPerRepetition.every((failed) => failed.includes(test))).sort((left, right) => left.localeCompare(right));
  const report = stabilityReport(repetitions, unstable, alwaysFailing);
  if (unstable.length > 0 || alwaysFailing.length > 0) {
    throw new Error(report);
  }
  return report;
}

export async function reproducibleServiceBuilds(pipeline: Pipeline): Promise<string> {
  const publishedApplication = (service: (typeof containerizedServices)[number], build: number) =>
    (service.nativeAot ? dotnetWorkspace(pipeline, nativeAotSdkImage) : dotnetWorkspace(pipeline))
      .withEnvVariable("PRICING_REPRODUCIBILITY_BUILD", `${build}`)
      .withExec([
        "dotnet", "publish", service.project, "-c", "Release", ...(service.nativeAot ? [] : ["-r", "linux-x64", "--self-contained", "false"]),
        "-p:OpenApiGenerateDocuments=false", "-o", "/published",
      ])
      .directory("/published");
  const digests = await inPool(
    containerizedServices.flatMap((service) => [publishedApplication(service, 1), publishedApplication(service, 2)]),
    parallelPublications,
    (published) => published.digest(),
  );
  const builds = containerizedServices.map((service, index) => ({ name: service.image, digests: digests.slice(2 * index, 2 * index + 2) }));
  const verdict = reproducibilityVerdict(builds);
  if (!verdict.passed) {
    throw new Error(verdict.report);
  }
  return verdict.report;
}
