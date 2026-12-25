import { explorationStrategyOf } from "../concurrencyExploration.js";
import { discoveredTests, inPool, testCountOf } from "../testPool.js";
import { parallelTestProcesses } from "./checkTools.js";
import { testedWithReport } from "./dotnetTests.js";
import { compiledWorkspace } from "./dotnetWorkspace.js";
import type { Pipeline } from "./pipeline.js";

export async function concurrencyTests(pipeline: Pipeline, explorationIterations = 300): Promise<string> {
  const compiled = compiledWorkspace(pipeline)
    .withEnvVariable("CONCURRENCY_EXPLORATION_ITERATIONS", `${explorationIterations}`)
    .withEnvVariable("CONCURRENCY_EXPLORATION_STRATEGY", explorationStrategyOf(explorationIterations));
  const project = "tests/Concurrency.Tests";
  const scenarioClass = "Concurrency.Tests.ConcurrencyScenariosTests";
  const scenarios = discoveredTests(await compiled.withExec(["dotnet", "test", project, "-c", "Release", "--no-build", "--list-tests"]).stdout(), scenarioClass);
  if (scenarios.length === 0) {
    throw new Error(`No Coyote scenario discovered in ${scenarioClass}.`);
  }
  const runs = [...scenarios.map((scenario) => ({ filter: ["--filter-method", scenario], expected: (count: number) => count === 1 })), { filter: ["--filter-not-class", scenarioClass], expected: (count: number) => count > 0 }];
  const explored = await inPool(runs, parallelTestProcesses, async ({ filter, expected }) => {
    const name = filter[0] === "--filter-method" ? `${filter[1].split(".").pop()}` : "Concurrency.Tests.Others";
    const summary = await (await testedWithReport(compiled, project, name, `/reports/tests/${name}`, filter)).stdout();
    if (!expected(testCountOf(summary))) {
      throw new Error(`Concurrency tests ${filter.join(" ")} ran ${testCountOf(summary)} tests:\n${summary}`);
    }
    return summary;
  });
  return `${scenarios.length} Coyote scenarios explored with ${explorationIterations} iterations each (${explorationStrategyOf(explorationIterations)} strategy), ${parallelTestProcesses} at a time\n${explored.join("\n")}`;
}
