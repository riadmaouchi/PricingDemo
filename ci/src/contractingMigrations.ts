import { existsSync, readdirSync, readFileSync } from "node:fs";
import { join, relative } from "node:path";

export type ContractingOperation = {
  migration: string;
  kind: "DropColumn" | "RenameColumn" | "DropTable" | "RenameTable";
  schema: string | null;
  table: string;
  column: string | null;
};

export type MappedTables = ReadonlyMap<string, ReadonlySet<string>>;

const contractingCall = /migrationBuilder\.(DropColumn|RenameColumn|DropTable|RenameTable)\(([\s\S]*?)\);/g;
const namedArgument = /(\w+):\s*"([^"]*)"/g;

function upMethodOf(migration: string): string {
  const start = migration.indexOf("void Up(");
  if (start < 0) {
    return "";
  }
  const end = migration.indexOf("void Down(", start);
  return end < 0 ? migration.slice(start) : migration.slice(start, end);
}

function argumentsOf(call: string): Map<string, string> {
  return new Map([...call.matchAll(namedArgument)].map((match) => [match[1] as string, match[2] as string]));
}

export function contractingOperationsOf(migrationName: string, migration: string): ContractingOperation[] {
  return [...upMethodOf(migration).matchAll(contractingCall)].map((match) => {
    const kind = match[1] as ContractingOperation["kind"];
    const named = argumentsOf(match[2] as string);
    const isTable = kind === "DropTable" || kind === "RenameTable";
    return {
      migration: migrationName,
      kind,
      schema: named.get("schema") ?? null,
      table: (isTable ? named.get("name") : named.get("table")) ?? "",
      column: isTable ? null : (named.get("name") ?? null),
    };
  });
}

const tableKey = (schema: string | null, table: string) => `${schema ?? ""}.${table}`;

export function mappedTablesOf(snapshot: string): Map<string, Set<string>> {
  const defaultSchema = /HasDefaultSchema\("([^"]+)"\)/.exec(snapshot)?.[1] ?? null;
  const tables = new Map<string, Set<string>>();
  for (const entity of snapshot.split("modelBuilder.Entity(").slice(1)) {
    const toTable = /\.ToTable\("([^"]+)"(?:,\s*"([^"]+)")?\)/.exec(entity);
    if (toTable === null) {
      continue;
    }
    const key = tableKey(toTable[2] ?? defaultSchema, toTable[1] as string);
    const columns = tables.get(key) ?? new Set<string>();
    for (const column of entity.matchAll(/\.HasColumnName\("([^"]+)"\)/g)) {
      columns.add(column[1] as string);
    }
    tables.set(key, columns);
  }
  return tables;
}

export function stillMappedBy(operation: ContractingOperation, mapped: MappedTables, defaultSchemas: readonly (string | null)[]): boolean {
  return [operation.schema, ...defaultSchemas].some((schema) => {
    const columns = mapped.get(tableKey(schema, operation.table));
    return columns !== undefined && (operation.column === null || columns.has(operation.column));
  });
}

export function describeContracting(operation: ContractingOperation): string {
  const target = operation.column === null ? `table ${operation.table}` : `column ${operation.table}.${operation.column}`;
  return `${operation.migration}: ${operation.kind} of ${target}, which the base branch still maps`;
}

export type ContractingVerdict = { passed: boolean; report: string };

export function contractingVerdict(refused: readonly string[], newMigrations: number): ContractingVerdict {
  if (refused.length === 0) {
    return { passed: true, report: `${newMigrations} new migration(s), none contracts what the base branch still reads` };
  }
  return {
    passed: false,
    report: [
      "A migration contracts the schema the running release still reads (expand/contract):",
      ...refused.map((line) => `- ${line}`),
      "Stop mapping it in one release, drop or rename it in the next.",
    ].join("\n"),
  };
}

function filesUnder(root: string, accept: (path: string) => boolean): string[] {
  if (!existsSync(root)) {
    return [];
  }
  return readdirSync(root, { recursive: true, withFileTypes: true })
    .filter((entry) => entry.isFile())
    .map((entry) => relative(root, join(entry.parentPath, entry.name)))
    .filter(accept);
}

const isMigrationsFile = (path: string) => /\/Persistence\/Migrations\/[^/]+\.cs$/.test(`/${path}`);
const isSnapshot = (path: string) => path.endsWith("ModelSnapshot.cs");
const isMigration = (path: string) => isMigrationsFile(path) && !isSnapshot(path) && !path.endsWith(".Designer.cs");

export function contractingMigrationsBetween(baselineRoot: string, currentRoot: string): ContractingVerdict {
  const baseline = new Set(filesUnder(baselineRoot, isMigrationsFile));
  const newMigrations = filesUnder(currentRoot, isMigration).filter((path) => !baseline.has(path));
  const refused: string[] = [];
  for (const path of newMigrations) {
    const directory = path.slice(0, path.lastIndexOf("/"));
    const snapshotPath = [...baseline].find((candidate) => candidate.startsWith(`${directory}/`) && isSnapshot(candidate));
    if (snapshotPath === undefined) {
      continue;
    }
    const snapshot = readFileSync(join(baselineRoot, snapshotPath), "utf8");
    const defaultSchema = /HasDefaultSchema\("([^"]+)"\)/.exec(snapshot)?.[1] ?? null;
    const mapped = mappedTablesOf(snapshot);
    const name = path.slice(path.lastIndexOf("/") + 1, -".cs".length);
    for (const operation of contractingOperationsOf(name, readFileSync(join(currentRoot, path), "utf8"))) {
      if (stillMappedBy(operation, mapped, [defaultSchema])) {
        refused.push(describeContracting(operation));
      }
    }
  }
  return contractingVerdict(refused, newMigrations.length);
}
