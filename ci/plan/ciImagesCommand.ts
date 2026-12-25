import { existsSync, readdirSync, readFileSync, statSync } from "node:fs";
import { dirname, join, normalize, relative } from "node:path";
import { pathToFileURL } from "node:url";
import { ciImageReferencesText, contentTagOf, directoryImageRoots, projectClosureOf, type RepositoryFile, recipeRoots, sharedDotnetBuildInputs } from "../src/ciImages.ts";
import { filesReachedFrom, imageRecipeFile } from "./pipelineChecks.ts";
import { pipelineFilesUnder } from "./pipelineFiles.ts";

const repositoryRoot = normalize(join(import.meta.dirname, "..", ".."));
const ignoredDirectories = new Set(["bin", "obj", "node_modules", "dist", "coverage", "reports", "test-results", "playwright-report", ".stryker-tmp", "StrykerOutput"]);
const registry = process.argv[2] ?? "";

function filesUnder(path: string): RepositoryFile[] {
  const absolute = join(repositoryRoot, path);
  if (!existsSync(absolute)) {
    return [];
  }
  if (statSync(absolute).isFile()) {
    return [{ path, content: readFileSync(absolute) }];
  }
  return readdirSync(absolute, { recursive: true, encoding: "utf8" })
    .filter((entry) => !entry.split("/").some((part) => ignoredDirectories.has(part)))
    .map((entry) => join(path, entry))
    .filter((file) => statSync(join(repositoryRoot, file)).isFile())
    .map((file) => ({ path: file, content: readFileSync(join(repositoryRoot, file)) }));
}

function referencedDirectoriesOf(directory: string): string[] {
  const projectFile = readdirSync(join(repositoryRoot, directory)).find((entry) => entry.endsWith(".csproj"));
  if (projectFile === undefined) {
    return [];
  }
  const project = readFileSync(join(repositoryRoot, directory, projectFile), "utf8");
  return [...project.matchAll(/<ProjectReference\s+Include="([^"]+)"/g)].map(([, include = ""]) =>
    relative(repositoryRoot, join(repositoryRoot, directory, dirname(include.replaceAll("\\", "/")))),
  );
}

function servicesOf(): { image: string; project: string }[] {
  const pipeline = readFileSync(join(repositoryRoot, "ci/src/checks/containerizedServices.ts"), "utf8");
  return [...pipeline.matchAll(/\{ project: "([^"]+)", image: "([^"]+)"/g)].map(([, project = "", image = ""]) => ({ project, image }));
}

const recipeFiles = [...filesReachedFrom([imageRecipeFile], pipelineFilesUnder(pathToFileURL(`${repositoryRoot}/`)))].sort((left, right) => left.localeCompare(right, "en"));
const recipe = contentTagOf([...recipeFiles, ...recipeRoots].flatMap(filesUnder), "recipe");
const shared = sharedDotnetBuildInputs.flatMap(filesUnder);
const tags = [
  ...servicesOf().map(({ image, project }) => ({
    name: image,
    tag: contentTagOf([...projectClosureOf(project, referencedDirectoriesOf).flatMap(filesUnder), ...shared], `${recipe} dotnet linux-x64`),
  })),
  ...directoryImageRoots.map(({ name, roots }) => ({ name, tag: contentTagOf(roots.flatMap(filesUnder), `${recipe} ${name}`) })),
];
console.log(ciImageReferencesText(registry, tags));
