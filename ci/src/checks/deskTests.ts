import { type Container, type Directory, ReturnType } from "@dagger.io/dagger";
import { deskFilesToRerun, failedDeskTestsOf, flakyLogLines, lastLines } from "../testReports.js";
import { webWorkspace } from "./deskWorkspace.js";
import { keptReports } from "./keptReports.js";
import type { Pipeline } from "./pipeline.js";

const reportsDirectory = "/web/test-reports";
const deskReporters = ["--reporter=default", "--reporter=junit", `--outputFile.junit=${reportsDirectory}/desk.xml`, "--reporter=json", `--outputFile.json=${reportsDirectory}/desk.json`];
let deskTestedOnce: Promise<Container> | undefined;

export function deskTested(pipeline: Pipeline): Promise<Container> {
  deskTestedOnce ??= passedOrExplained(testedWith(pipeline, "test"));
  return deskTestedOnce;
}

export async function deskCoverage(pipeline: Pipeline): Promise<Directory> {
  const tested = testedWith(pipeline, "test:coverage");
  const reports = await tested.directory(reportsDirectory).sync().catch(() => undefined);
  if (reports) {
    keptReports.others.push({ name: "desk-tests", directory: reports });
  }
  const passed = await passedOrExplained(tested);
  return passed
    .withExec(["sh", "-c", String.raw`awk -v RS='end_of_record\n' -v ORS='end_of_record\n' '!/SF:[^\n]*(testkit|testSetup)/' coverage/lcov.info | sed 's|^SF:|SF:web/|' > coverage/lcov.sonar && mv coverage/lcov.sonar coverage/lcov.info`])
    .directory("/web/coverage")
    .sync();
}

function testedWith(pipeline: Pipeline, script: "test" | "test:coverage"): Container {
  return webWorkspace(pipeline).withExec(["npm", "run", script, "--", ...deskReporters], { expect: ReturnType.Any });
}

async function passedOrExplained(tested: Container): Promise<Container> {
  if ((await tested.exitCode()) === 0) {
    return tested;
  }
  const failed = failedDeskTestsOf(await tested.file(`${reportsDirectory}/desk.json`).contents().catch(() => ""));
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
