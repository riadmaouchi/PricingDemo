import { dag, type Directory, ReturnType } from "@dagger.io/dagger";
import { isolationConfigFile, mutatedFileNameOf, mutatePatternOf, mutationScopeOf, mutationSessionsOf, type MutationTarget, strykerConfigOf, strykerOptionsOf, targetsOfGroup } from "../mutationScope.js";
import { parallelTestProcesses } from "./checkTools.js";
import { dotnetWorkspace } from "./dotnetWorkspace.js";
import { keptReports } from "./keptReports.js";
import type { Pipeline } from "./pipeline.js";

export async function mutationTests(pipeline: Pipeline, projects = "*", files = "*", group = ""): Promise<Directory> {
  const workspace = dotnetWorkspace(pipeline);
  const named = new Set(projects.split(",").map((project) => project.trim()).filter((project) => project.length > 0));
  const sources = await pipeline.source.glob("src/**/*.cs");
  const sourceOf = (target: MutationTarget, name: string) =>
    sources.find((path) => path.endsWith(`/${mutatedFileNameOf(name)}`) && path.includes(`/${target.project.replace(/\.csproj$/, "")}/`));
  const targetsToMutate = targetsOfGroup(await mutationTargets(pipeline), group, files);
  const scoped = await Promise.all((named.has("*")
    ? targetsToMutate
    : targetsToMutate.filter(
        (target) => named.has(target.project.replace(/\.csproj$/, "")) || named.has(target.testProject.split("/").pop() ?? ""),
      )
  ).map(async (target) => {
    const scope = mutationScopeOf(target, files);
    const patterns = await Promise.all(
      (scope.kind === "files" ? scope.names : []).flatMap((name) => {
        const path = sourceOf(target, name);
        return path === undefined ? [] : [pipeline.source.file(path).contents().then((source) => mutatePatternOf(name, source))];
      }),
    );
    return { target, mutate: patterns.flatMap((pattern) => ["--mutate", pattern]), runs: scope.kind === "wholeProject" || patterns.length > 0 };
  }));
  const targets = scoped.filter((entry) => entry.runs).map((entry) => entry.target);
  const mutatedFilesOf = (project: string): string[] => scoped.find((entry) => entry.target.project === project)?.mutate ?? [];
  const mutated = await Promise.all(
    targets.map((target) => {
      const config = strykerConfigOf(target);
      return (config === null ? workspace : workspace.withNewFile(`/workspace/${target.testProject}/${isolationConfigFile}`, config))
        .withWorkdir(`/workspace/${target.testProject}`)
        .withExec(
          [
            "dotnet", "stryker", "--project", target.project, ...strykerOptionsOf(target), "--concurrency", String(mutationSessionsOf(target, targets, parallelTestProcesses)),
            "--reporter", "html", "--reporter", "json", "--reporter", "progress", "--output", `/mutation/${target.project}`, ...mutatedFilesOf(target.project),
          ],
          { expect: ReturnType.Any },
        )
        .sync();
    }),
  );
  const reports = mutated.reduce(
    (kept, container, index) => kept.withDirectory(targets[index].project, container.directory(`/mutation/${targets[index].project}`)),
    dag.directory(),
  );
  keptReports.others.push({ name: "mutation", directory: reports });
  const exitCodes = await Promise.all(mutated.map((container) => container.exitCode()));
  const belowTheirFloor = targets.filter((_, index) => exitCodes[index] !== 0).map((target) => `${target.project} (floor ${target.breakAt ?? 80})`);
  if (belowTheirFloor.length > 0) {
    throw new Error(`mutation score below the floor of ${belowTheirFloor.join(", ")}; the HTML and JSON reports of every project are in the mutation reports`);
  }
  return reports;
}

export async function mutationTargets(pipeline: Pipeline): Promise<MutationTarget[]> {
  return JSON.parse(await pipeline.source.file("ci/mutation-targets.json").contents());
}
