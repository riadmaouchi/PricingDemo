import { type Container, dag, type Directory, ReturnType } from "@dagger.io/dagger";
import { deskMutationCommand, deskMutationFailure } from "../deskMutationOutcome.js";
import { withAnExitCodeDaggerKeeps } from "../exitCodes.js";
import { groupSummary } from "../testReports.js";
import { parallelTestProcesses } from "./checkTools.js";
import { webWorkspace } from "./deskWorkspace.js";
import type { Pipeline } from "./pipeline.js";

const longestMutationInMinutes = 160;

export function webMutationTests(pipeline: Pipeline, baseline?: Directory, mutatedFiles = "*"): Directory {
  return webMutationRun(pipeline, baseline, mutatedFiles, ReturnType.Success).directory("/web/reports");
}

export function webMutationRun(pipeline: Pipeline, baseline: Directory | undefined, mutatedFiles: string, expect: ReturnType, longestMinutes = longestMutationInMinutes): Container {
  const workspace = baseline
    ? webWorkspace(pipeline).withDirectory("/web/reports", baseline, { include: ["stryker-incremental.json"] })
    : webWorkspace(pipeline);
  const onlyChangedFiles = mutatedFiles === "*" ? [] : ["--mutate", mutatedFiles, "--ignoreStatic"];
  return workspace.withExec(withAnExitCodeDaggerKeeps(deskMutationCommand(longestMinutes, parallelTestProcesses, onlyChangedFiles)), { expect });
}

export async function deskMutation(pipeline: Pipeline, baseline: Directory, mutatedFiles = "*", longestMinutes = longestMutationInMinutes): Promise<Directory> {
  const mutation = webMutationRun(pipeline, baseline, mutatedFiles, ReturnType.Any, longestMinutes);
  const passed = (await mutation.exitCode()) === 0;
  const reports = await mutation.directory("/web/reports").sync().catch(() => dag.directory());
  const detail = passed ? "" : deskMutationFailure(await mutation.stdout(), longestMinutes);
  return reports.withNewFile("verdict", passed ? "passed" : "failed").withNewFile("summary.md", groupSummary("desk-mutation", passed, detail, []));
}
