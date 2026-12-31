import { type Container, dag, type Directory, type File } from "@dagger.io/dagger";
import { findingsByFile, generatedSources, inspectedFilesOf, verdictOf } from "../codeInspection.js";
import { newMigrationsBetween } from "../newMigrations.js";
import { migrationsReadNote } from "../summaryNotes.js";
import { compiledWorkspace } from "./dotnetWorkspace.js";
import { nodeImage } from "./imageVersions.js";
import { keptReports } from "./keptReports.js";
import type { Pipeline } from "./pipeline.js";

const spectralImage = "stoplight/spectral:6.17.1";
const oasdiffImage = "tufin/oasdiff:v1.44.0";
const bufImage = "bufbuild/buf:1.76.0";
const squawkVersion = "2.77.0";
const migrationFiles = "src/**/Persistence/Migrations/*.cs";
const apiDocuments = ["instruments-api.json", "pricing-parameters-api.json", "positions-api.json", "token-ledger-api.json", "request-history-api.json", "trader-agent-api.json", "market-news-api.json", "quoting-backtester.json", "client-api.json"];

const inspectionCache = "/inspection-cache";
const inspectionReport = "/workspace/inspection.sarif";

function inspectedWorkspace(pipeline: Pipeline, files: string, cacheOfTheNight = dag.directory()): Container {
  const inspected = inspectedFilesOf(files);
  return compiledWorkspace(pipeline)
    .withDirectory(inspectionCache, cacheOfTheNight)
    .withExec([
      "dotnet", "jb", "inspectcode", "PricingDemo.slnx", "--no-build", "--properties:Configuration=Release", "--severity=WARNING", "--format=Sarif",
      `--output=${inspectionReport}`, `--caches-home=${inspectionCache}`, `--exclude=${generatedSources.join(";")}`, ...(inspected ? [`--include=${inspected.join(";")}`] : []),
    ]);
}

export function codeInspectionReport(pipeline: Pipeline, files = "*"): File {
  return inspectedWorkspace(pipeline, files).file(inspectionReport);
}

export function codeInspectionCache(pipeline: Pipeline, previousCache?: Directory): Directory {
  return inspectedWorkspace(pipeline, "*", previousCache).directory(inspectionCache);
}

export async function codeInspection(pipeline: Pipeline, files = "*", cacheOfTheNight?: Directory): Promise<string> {
  const workspace = inspectedWorkspace(pipeline, files, cacheOfTheNight);
  const inspection = workspace.file(inspectionReport);
  keptReports.sarif.push({ name: "inspectcode", file: inspection });
  const report = JSON.parse(await inspection.contents());
  if (!cacheOfTheNight) {
    keptReports.others.push({ name: "inspection-cache", directory: workspace.directory(inspectionCache) });
  }
  const baseline = JSON.parse(await pipeline.source.file("eng/code-inspection-baseline.json").contents());
  const verdict = verdictOf(baseline, findingsByFile(report), inspectedFilesOf(files));
  if (!verdict.passed) {
    throw new Error(verdict.lines.join("\n"));
  }
  return verdict.lines.join("\n");
}

export function openApiDocuments(pipeline: Pipeline): Directory {
  return compiledWorkspace(pipeline).directory("/workspace/api");
}

export function openApiLint(pipeline: Pipeline): Promise<string> {
  return dag
    .container()
    .from(spectralImage)
    .withDirectory("/api", openApiDocuments(pipeline))
    .withFile("/api/.spectral.yaml", pipeline.source.file("api/.spectral.yaml"))
    .withWorkdir("/api")
    .withExec(["spectral", "lint", "--fail-severity", "warn", "--ruleset", ".spectral.yaml", ...apiDocuments])
    .stdout();
}

export async function openApiBreakingChanges(pipeline: Pipeline, baseline: Directory): Promise<string> {
  const current = openApiDocuments(pipeline);
  let checker = dag.container().from(oasdiffImage).withDirectory("/baseline", baseline).withDirectory("/current", current);
  const publishedDocuments = new Set(await baseline.entries());
  for (const document of apiDocuments.filter((candidate) => publishedDocuments.has(candidate))) {
    checker = checker.withExec(["oasdiff", "breaking", `/baseline/${document}`, `/current/${document}`, "--fail-on", "ERR"]);
  }
  return checker.stdout();
}

export function protoLint(pipeline: Pipeline): Promise<string> {
  return dag.container().from(bufImage).withDirectory("/workspace", pipeline.source).withWorkdir("/workspace").withExec(["buf", "lint"]).withExec(["buf", "format", "--diff", "--exit-code"]).stdout();
}

export function protoBreakingChanges(pipeline: Pipeline, baseline: Directory): Promise<string> {
  return dag
    .container()
    .from(bufImage)
    .withDirectory("/workspace", pipeline.source)
    .withDirectory("/baseline", baseline)
    .withWorkdir("/workspace")
    .withExec(["buf", "breaking", "--against", "/baseline"])
    .stdout();
}

export function messageBreakingChanges(pipeline: Pipeline, baseline: Directory): Promise<string> {
  return dag
    .container()
    .from(nodeImage)
    .withDirectory("/current", pipeline.source.directory("api"), { include: ["messages.json"] })
    .withDirectory("/baseline", baseline, { include: ["messages.json"] })
    .withFile("/checker/src/messageContracts.ts", pipeline.source.file("ci/src/messageContracts.ts"))
    .withFile("/checker/cli/messageBreakingChanges.ts", pipeline.source.file("ci/cli/messageBreakingChanges.ts"))
    .withExec(["node", "/checker/cli/messageBreakingChanges.ts"])
    .stdout();
}

export function contractingMigrations(pipeline: Pipeline, baseline: Directory): Promise<string> {
  return dag
    .container()
    .from(nodeImage)
    .withDirectory("/workspace", pipeline.source, { include: ["src/**/Persistence/Migrations/*.cs"] })
    .withDirectory("/baseline", baseline, { include: ["src/**/Persistence/Migrations/*.cs"] })
    .withFile("/checker/src/contractingMigrations.ts", pipeline.source.file("ci/src/contractingMigrations.ts"))
    .withFile("/checker/cli/contractingMigrations.ts", pipeline.source.file("ci/cli/contractingMigrations.ts"))
    .withExec(["node", "/checker/cli/contractingMigrations.ts"])
    .stdout();
}

export async function migrationsHoldNoLongLock(pipeline: Pipeline, baseline: Directory): Promise<string> {
  const added = newMigrationsBetween(await baseline.glob(migrationFiles), await pipeline.source.glob(migrationFiles));
  if (added.length === 0) {
    keptReports.notes.push(migrationsReadNote(0));
    return "no new migration";
  }
  const scripts = added.map((_, index) => `/migrations/${index}.sql`);
  const written = added.reduce(
    (workspace, { adapters, after }, index) =>
      workspace.withExec(["dotnet", "ef", "migrations", "script", after, "--project", adapters, "--startup-project", adapters, "--configuration", "Release", "--no-build", "--output", scripts[index] as string]),
    compiledWorkspace(pipeline).withDirectory("/migrations", dag.directory()),
  );
  const read = await dag
    .container()
    .from(nodeImage)
    .withExec(["npm", "install", "--global", "--ignore-scripts", `squawk-cli@${squawkVersion}`])
    .withDirectory("/migrations", written.directory("/migrations"))
    .withFile("/migrations/squawk.toml", pipeline.source.file("ci/squawk.toml"))
    .withWorkdir("/migrations")
    .withExec(["squawk", "--config", "squawk.toml", ...scripts])
    .stdout();
  keptReports.notes.push(migrationsReadNote(added.length));
  return read;
}
