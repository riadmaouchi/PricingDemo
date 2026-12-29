import { existsSync, readdirSync, readFileSync } from "node:fs";
import { benchmarkClassOf, benchmarksCoveringChanges } from "./benchmarkSelection.ts";
import { changedScenariosOf } from "./changedScenarios.ts";
import { changedLinesOf, deskFilesWithChangedLines, testsOnlyAddedToOf, withChangedLines } from "./changedLines.ts";
import { planOfCommandLine } from "./ciPlan.ts";
import { pipelineFilesUnder } from "./pipelineFiles.ts";
import { type DotnetProject, referencesOf } from "./testedProjects.ts";

const repositoryRoot = new URL("../../", import.meta.url);
const dotnetProjects: DotnetProject[] = ["src", "tests", "benchmarks"]
  .filter((root) => existsSync(new URL(root, repositoryRoot)))
  .flatMap((root) =>
  readdirSync(new URL(root, repositoryRoot), { recursive: true, encoding: "utf8" })
    .filter((path) => path.endsWith(".csproj") && !path.split("/").some((part) => part === "bin" || part === "obj"))
    .map((path) => {
      const directory = `${root}/${path.split("/").slice(0, -1).join("/")}`;
      return { directory, references: referencesOf(directory, readFileSync(new URL(`${root}/${path}`, repositoryRoot), "utf8")) };
    }),
);
const changedFilesText = readFileSync(0, "utf8");
const changedLinesFile = process.env.CHANGED_LINES_FILE;
const changedLines = changedLinesFile !== undefined && existsSync(changedLinesFile) ? readFileSync(changedLinesFile, "utf8") : "";
const rangesByFile = changedLinesOf(changedLines);
const testsOnlyAddedTo = testsOnlyAddedToOf(changedLines);
const planned = planOfCommandLine(
  process.argv.slice(2),
  changedFilesText,
  (path) => JSON.parse(readFileSync(new URL(path, repositoryRoot), "utf8")),
  (path) => existsSync(new URL(`web/${path}`, repositoryRoot)),
  dotnetProjects,
  pipelineFilesUnder(repositoryRoot),
  testsOnlyAddedTo,
);
const benchmarkDirectory = new URL("benchmarks/Pricing.Benchmarks/", repositoryRoot);
const benchmarkClasses = existsSync(benchmarkDirectory)
  ? readdirSync(benchmarkDirectory)
      .filter((name) => name.endsWith("Benchmarks.cs"))
      .map((name) => benchmarkClassOf(name, readFileSync(new URL(name, benchmarkDirectory), "utf8")))
  : [];
const runsEverything = ["everything", "nightly", "release"].includes(process.argv[2] ?? "");
const covering = runsEverything ? [] : benchmarksCoveringChanges(changedFilesText.split("\n").map((line) => line.trim()), benchmarkClasses);
const groups = covering.length > 0 && !planned.groups.includes("benchmarks") ? [...planned.groups, "benchmarks"] : planned.groups;
const mutatedFiles = withChangedLines(planned.mutatedFiles, rangesByFile, testsOnlyAddedTo);
const mutatedDeskFiles = deskFilesWithChangedLines(planned.mutatedDeskFiles, changedFilesText.split("\n").map((line) => line.trim()), rangesByFile, testsOnlyAddedTo);
console.log(JSON.stringify({ ...planned, mutatedFiles, mutatedDeskFiles, groups, benchmarkClasses: covering.join(","), changedScenarios: runsEverything ? "" : changedScenariosOf(changedFilesText.split("\n")).join(",") }));
