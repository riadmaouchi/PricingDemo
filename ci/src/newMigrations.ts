export type NewMigrations = { adapters: string; after: string };

const migrationFile = /^(src\/.+)\/Persistence\/Migrations\/(\d{14}_\w+)\.cs$/;

function migrationsByAdapters(files: readonly string[]): Map<string, string[]> {
  const migrations = new Map<string, string[]>();
  for (const file of files) {
    const [, adapters, migration] = migrationFile.exec(file) ?? [];
    if (adapters !== undefined && migration !== undefined) {
      migrations.set(adapters, [...(migrations.get(adapters) ?? []), migration]);
    }
  }
  return migrations;
}

export function newMigrationsBetween(baseline: readonly string[], current: readonly string[]): NewMigrations[] {
  const released = migrationsByAdapters(baseline);
  return [...migrationsByAdapters(current)].flatMap(([adapters, migrations]) => {
    const known = released.get(adapters) ?? [];
    const latest = [...known].sort((left, right) => left.localeCompare(right)).at(-1);
    return latest !== undefined && migrations.some((migration) => !known.includes(migration)) ? [{ adapters, after: latest }] : [];
  });
}
