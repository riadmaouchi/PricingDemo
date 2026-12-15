import { readdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { run } from "./externalCommands.ts";
import { withoutCommentLines } from "./generatedCode.ts";
import { confinedPath } from "./workspacePaths.ts";

const [adaptersArgument, migrationName] = process.argv.slice(2);
if (!adaptersArgument || !migrationName) {
  throw new Error("usage: addMigrationCommand.ts <adapters project directory> <migration name>");
}
const adaptersProject = confinedPath(adaptersArgument);
run("dotnet", ["ef", "migrations", "add", migrationName, "--project", adaptersProject, "--startup-project", adaptersProject, "--output-dir", "Persistence/Migrations"]);
const migrations = join(adaptersProject, "Persistence", "Migrations");
for (const file of readdirSync(migrations, { recursive: true, encoding: "utf8" }).filter((path) => path.endsWith(".cs"))) {
  const path = join(migrations, file);
  writeFileSync(path, withoutCommentLines(readFileSync(path, "utf8")));
}
