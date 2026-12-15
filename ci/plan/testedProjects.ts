export interface DotnetProject {
  directory: string;
  references: string[];
}

export const everyTestProject = "*";

const dotnetInputs = [/\.cs$/, /\.csproj$/, /\.props$/, /\.targets$/, /packages\.lock\.json$/, /^global\.json$/, /\.slnx$/, /^dotnet-tools\.json$/, /^nuget\.config$/, /^api\//, /\.proto$/, /\.editorconfig$/, /BannedSymbols\.txt$/, /\.json$/];

const isDotnetInput = (path: string) => dotnetInputs.some((pattern) => pattern.test(path));

export function projectOwning(path: string, projects: readonly DotnetProject[]): DotnetProject | undefined {
  return projects
    .filter((project) => path.startsWith(`${project.directory}/`))
    .reduce<DotnetProject | undefined>((deepest, project) => (deepest === undefined || project.directory.length > deepest.directory.length ? project : deepest), undefined);
}

export function referencingProjects(changed: ReadonlySet<string>, projects: readonly DotnetProject[]): Set<string> {
  const affected = new Set(changed);
  let grew = true;
  while (grew) {
    grew = false;
    for (const project of projects) {
      if (!affected.has(project.directory) && project.references.some((reference) => affected.has(reference))) {
        affected.add(project.directory);
        grew = true;
      }
    }
  }
  return affected;
}

export function testedProjects(changedFiles: readonly string[], projects: readonly DotnetProject[]): string {
  const changedProjects = new Set<string>();
  for (const path of changedFiles) {
    const owner = projectOwning(path, projects);
    if (owner !== undefined) {
      changedProjects.add(owner.directory);
    } else if ((path.startsWith("src/") || path.startsWith("tests/") || !path.includes("/")) && isDotnetInput(path)) {
      return everyTestProject;
    } else if (path.startsWith("api/")) {
      return everyTestProject;
    }
  }
  return [...referencingProjects(changedProjects, projects)]
    .filter((directory) => directory.startsWith("tests/"))
    .sort((left, right) => left.localeCompare(right))
    .join(",");
}

export function referencesOf(projectDirectory: string, projectFile: string): string[] {
  return [...projectFile.matchAll(/<ProjectReference\s+Include="([^"]+)\.csproj"/g)].flatMap((match) => {
    const relative = match[1]?.replaceAll("\\", "/");
    if (relative === undefined) {
      return [];
    }
    const parts = [...projectDirectory.split("/"), ...relative.split("/").slice(0, -1)];
    const resolved: string[] = [];
    for (const part of parts) {
      if (part === "..") {
        resolved.pop();
      } else if (part !== "." && part !== "") {
        resolved.push(part);
      }
    }
    return [resolved.join("/")];
  });
}
