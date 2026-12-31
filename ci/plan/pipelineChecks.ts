export type PipelineFiles = ReadonlyMap<string, string>;

export const checkFilesByGroup: Readonly<Record<string, readonly string[]>> = {
  quality: ["quality"],
  concurrency: ["concurrency"],
  mutation: ["mutation"],
  desk: ["deskChecks"],
  "desk-mutation": ["deskMutation"],
  images: ["images"],
  deployment: ["deployment"],
  platform: ["platform"],
  contracts: ["contracts"],
  static: ["statics", "site", "dependencies", "codeFormat"],
};

export const desktopShellCheckFile = "ci/src/checks/statics.ts";
export const formatCheckFile = "ci/src/checks/codeFormat.ts";
export const imageRecipeFile = "ci/src/checks/imageRecipes.ts";

function resolved(directory: string, relativePath: string): string {
  const parts = directory.split("/");
  for (const part of relativePath.split("/")) {
    if (part === "..") {
      parts.pop();
    } else if (part !== ".") {
      parts.push(part);
    }
  }
  return parts.join("/");
}

function filesReadBy(path: string, content: string): string[] {
  const directory = path.split("/").slice(0, -1).join("/");
  const imported = [...content.matchAll(/from "(\.[^"]+)"/g)].map(([, file = ""]) => resolved(directory, file.replace(/\.js$/, ".ts")));
  const named = [...content.matchAll(/["/](ci\/[A-Za-z0-9./_-]+\.(?:ts|json|toml))"/g)].map(([, file = ""]) => file);
  return [...imported, ...named];
}

export function filesReachedFrom(entries: readonly string[], files: PipelineFiles): Set<string> {
  const reached = new Set<string>();
  const pending = [...entries];
  while (pending.length > 0) {
    const path = pending.pop() ?? "";
    if (reached.has(path)) {
      continue;
    }
    reached.add(path);
    pending.push(...filesReadBy(path, files.get(path) ?? ""));
  }
  return reached;
}

const checkedByModuleTests = ["ci/plan/", "ci/test/", "ci/budget/", "ci/cli/", "ci/stage-budget.json"];
const isAnotherWorkflow = (path: string) => path.startsWith(".github/workflows/") && path !== ".github/workflows/ci.yml";

export const belongsToThePipeline = (path: string) => path.startsWith(".github/") || path.startsWith("ci/") || path === "dagger.json";

const checkFilesOf = (group: string) => (checkFilesByGroup[group] ?? []).map((name) => `ci/src/checks/${name}.ts`);

export const changesHowTestsRun = (path: string, files: PipelineFiles) => filesReachedFrom(checkFilesOf("quality"), files).has(path);

export const changesTheDesktopCheck = (path: string, files: PipelineFiles) => filesReachedFrom([desktopShellCheckFile], files).has(path);

export const changesTheFormatCheck = (path: string, files: PipelineFiles) => filesReachedFrom([formatCheckFile], files).has(path);

export function groupsOfPipelineChange(path: string, files: PipelineFiles): "every group" | string[] {
  const groups = Object.keys(checkFilesByGroup).filter((group) => filesReachedFrom(checkFilesOf(group), files).has(path));
  const isAlwaysTested = [...checkedByModuleTests, "ci/src/checks/"].some((directory) => path.startsWith(directory)) || isAnotherWorkflow(path);
  if (groups.length === Object.keys(checkFilesByGroup).length || (groups.length === 0 && !isAlwaysTested)) {
    return "every group";
  }
  return [...new Set([...groups, "quality", "static"])];
}
