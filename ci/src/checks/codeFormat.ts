import { inspectedFilesOf } from "../codeInspection.js";
import { dotnetWorkspace } from "./dotnetWorkspace.js";
import type { Pipeline } from "./pipeline.js";

export function codeFormat(pipeline: Pipeline, files = "*"): Promise<string> {
  const formatted = inspectedFilesOf(files);
  const scope = formatted ? `${formatted.length} changed file(s)` : "the whole solution";
  return dotnetWorkspace(pipeline)
    .withExec(["dotnet", "format", "PricingDemo.slnx", "--verify-no-changes", "--no-restore", ...(formatted ? ["--include", ...formatted] : [])])
    .withExec(["echo", `dotnet format: whitespace, style, import order and analyzers as committed in ${scope}`])
    .stdout();
}
