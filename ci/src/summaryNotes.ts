export function migrationsReadNote(migrations: number): string {
  return migrations === 0 ? "Squawk: no new migration to read." : `Squawk: ${migrations} new migration${migrations === 1 ? "" : "s"} read, no lock that stops the writes of a table.`;
}
