import { existsSync, readdirSync, readFileSync } from "node:fs";
import { planOfCommandLine } from "./ciPlan.ts";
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
console.log(
  JSON.stringify(
    planOfCommandLine(
      process.argv.slice(2),
      readFileSync(0, "utf8"),
      (path) => JSON.parse(readFileSync(new URL(path, repositoryRoot), "utf8")),
      (path) => existsSync(new URL(`web/${path}`, repositoryRoot)),
      dotnetProjects,
    ),
  ),
);
