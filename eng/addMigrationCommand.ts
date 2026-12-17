import { readdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { repositoryRoot, run } from "./externalCommands.ts";
import { withoutCommentLines } from "./generatedCode.ts";

const adaptersProjects = new Map(
  readdirSync(join(repositoryRoot, "src"), { withFileTypes: true })
    .filter((entry) => entry.isDirectory())
    .map((entry) => entry.name)
    .flatMap((context) =>
    readdirSync(join(repositoryRoot, "src", context))
      .filter((project) => project === `${context}.Adapters`)
      .map((project) => [context, join(repositoryRoot, "src", context, project)] as const),
  ),
);
const [context, migrationName] = process.argv.slice(2);
const adaptersProject = adaptersProjects.get(context ?? "");
if (adaptersProject === undefined || !migrationName) {
  throw new Error(`usage: addMigrationCommand.ts <context: ${[...adaptersProjects.keys()].join(", ")}> <migration name>`);
}
run("dotnet", ["ef", "migrations", "add", migrationName, "--project", adaptersProject, "--startup-project", adaptersProject, "--output-dir", "Persistence/Migrations"]);
const migrations = join(adaptersProject, "Persistence", "Migrations");
for (const file of readdirSync(migrations, { recursive: true, encoding: "utf8" }).filter((path) => path.endsWith(".cs"))) {
  const path = join(migrations, file);
  writeFileSync(path, withoutCommentLines(readFileSync(path, "utf8")));
}
