import { dag, type Directory } from "@dagger.io/dagger";
import { benchmarkFilterOf } from "../benchmarkFilter.js";
import { dotnetWorkspace } from "./dotnetWorkspace.js";
import { nodeImage } from "./imageVersions.js";
import type { Pipeline } from "./pipeline.js";

export function benchmarks(pipeline: Pipeline, classes = ""): Directory {
  const selected = classes.split(",").map((name) => name.trim()).filter((name) => name.length > 0);
  return dotnetWorkspace(pipeline)
    .withExec(["dotnet", "run", "-c", "Release", "--project", "benchmarks/Pricing.Benchmarks", "--", "--filter", ...benchmarkFilterOf(selected), "--job", "short", "--exporters", "json", "--artifacts", "/benchmarks"])
    .directory("/benchmarks/results");
}

export function benchmarkAllocationBudget(pipeline: Pipeline, classes = ""): Promise<string> {
  return dag
    .container()
    .from(nodeImage)
    .withDirectory("/workspace/eng", pipeline.source.directory("eng"))
    .withFile("/workspace/benchmarks/allocation-budget.json", pipeline.source.file("benchmarks/allocation-budget.json"))
    .withDirectory("/workspace/BenchmarkDotNet.Artifacts/results", benchmarks(pipeline, classes))
    .withWorkdir("/workspace")
    .withExec(["node", "eng/benchmarkBudgetCommand.ts", ...(classes.trim() === "" ? [] : ["--selected-only"])])
    .stdout();
}
