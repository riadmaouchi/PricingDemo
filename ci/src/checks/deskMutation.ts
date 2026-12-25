import { type Container, dag, type Directory, ReturnType } from "@dagger.io/dagger";
import { groupSummary } from "../testReports.js";
import { parallelTestProcesses } from "./checkTools.js";
import { webWorkspace } from "./deskWorkspace.js";
import type { Pipeline } from "./pipeline.js";

const mutationFailureOf = (output: string) =>
  output.split("\n").filter((line) => /mutation score|breaking threshold/i.test(line)).slice(-2).join("\n") || "desk mutation failed";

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

export async function deskMutation(pipeline: Pipeline, baseline: Directory, mutatedFiles = "*"): Promise<Directory> {
  const mutation = webMutationRun(pipeline, baseline, mutatedFiles, ReturnType.Any);
  const passed = (await mutation.exitCode()) === 0;
  const reports = await mutation.directory("/web/reports").sync().catch(() => dag.directory());
  const detail = passed ? "" : mutationFailureOf(await mutation.stdout());
  return reports.withNewFile("verdict", passed ? "passed" : "failed").withNewFile("summary.md", groupSummary("desk-mutation", passed, detail, []));
}
