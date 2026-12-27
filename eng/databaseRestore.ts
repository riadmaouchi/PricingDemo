export interface TableContent {
  readonly table: string;
  readonly rows: number;
  readonly digest: string;
}

export interface RestoredDatabase {
  readonly name: string;
  readonly source: readonly TableContent[];
  readonly restored: readonly TableContent[];
}

export const databasesHoldingDataOnceThePlatformRuns: readonly string[] = ["instruments", "pricing-parameters", "market-history", "keycloak"];

export const migrationHistoryTable = "__EFMigrationsHistory";

export const clusterOf = (database: string) => `pricing-platform-${database}-db`;
export const databaseOfCluster = (cluster: string) => cluster.replace(/^pricing-platform-/, "").replace(/-db$/, "");
export const ownerOf = (database: string) => database.replaceAll("-", "_");
const schemaOf = (database: string) => (database === "keycloak" ? "public" : ownerOf(database));
export const readerOf = (database: string) => (database === "keycloak" ? "keycloak" : `${ownerOf(database)}_runtime`);

export const tablesQueryOf = (database: string) =>
  `select format('%I.%I', schemaname, tablename) from pg_tables where schemaname = '${schemaOf(database)}' order by tablename`;

export const contentQueryOf = (tables: readonly string[]) =>
  tables.map((table) => `select '${table}', count(*), coalesce(sum(hashtextextended(line::text, 0)::numeric), 0) from ${table} line`).join(" union all ");

export function contentOf(answer: string): TableContent[] {
  return answer
    .split("\n")
    .filter((line) => line.length > 0)
    .map((line) => {
      const [table, rows, digest] = line.split("|");
      if (table === undefined || digest === undefined || !/^\d+$/.test(rows ?? "")) {
        throw new Error(`unreadable table content: ${line}`);
      }
      return { table, rows: Number(rows), digest };
    });
}

export const sameContent = (first: readonly TableContent[], second: readonly TableContent[]) => JSON.stringify(first) === JSON.stringify(second);

const rowsOf = (tables: readonly TableContent[]) => tables.filter(({ table }) => !table.includes(migrationHistoryTable)).reduce((total, { rows }) => total + rows, 0);

export function restoreProblemsOf({ name, source, restored }: RestoredDatabase): string[] {
  if (source.length === 0) {
    return [`${name} holds no table, nothing was proven`];
  }
  const restoredTables = new Map(restored.map((content) => [content.table, content]));
  const sourceTables = new Set(source.map(({ table }) => table));
  const nothingToCompare = databasesHoldingDataOnceThePlatformRuns.includes(name) && rowsOf(source) === 0 ? [`${name} was empty before its restore, nothing was proven`] : [];
  const different = source.flatMap(({ table, rows, digest }) => {
    const found = restoredTables.get(table);
    if (found === undefined) {
      return [`${name}: ${table} is missing once restored`];
    }
    if (found.rows !== rows) {
      return [`${name}: ${table} holds ${found.rows} rows once restored instead of ${rows}`];
    }
    return found.digest === digest ? [] : [`${name}: ${table} holds other values once restored`];
  });
  const unexpected = restored.filter(({ table }) => !sourceTables.has(table)).map(({ table }) => `${name}: ${table} appeared with the restore`);
  return [...nothingToCompare, ...different, ...unexpected];
}

export function restoreReport(databases: readonly RestoredDatabase[], restoreSeconds: number): string {
  return [
    `Databases restored from their backups in ${Math.round(restoreSeconds)} s`,
    "",
    "| Database | Tables | Rows | Restored |",
    "|---|---:|---:|---|",
    ...databases.map((database) => `| ${database.name} | ${database.source.length} | ${rowsOf(database.source)} | ${restoreProblemsOf(database).length === 0 ? "identical" : "different"} |`),
  ].join("\n");
}

export const isArchived = (lastArchived: string, needed: string) => /^[0-9A-F]{24}$/.test(lastArchived) && lastArchived >= needed;
