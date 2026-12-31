export function migrationsReadNote(migrations: number): string {
  if (migrations === 0) {
    return "Squawk: no new migration to read.";
  }
  return `Squawk: ${migrations} new migration${migrations === 1 ? "" : "s"} read, no lock that stops the writes of a table.`;
}
