const announcedDocument = /Answers of (\S+) against its document/;
const generatedRequests = /^\s*(\d+) generated, (\d+) passed/;

export function migrationsReadNote(migrations: number): string {
  return migrations === 0 ? "Squawk: no new migration to read." : `Squawk: ${migrations} new migration${migrations === 1 ? "" : "s"} read, no lock that stops the writes of a table.`;
}

export function scenariosPlayedNote(listed: string): string {
  const total = /^Total: (\d+) tests? in \d+ files?$/m.exec(listed)?.[1];
  if (!total) {
    throw new Error(`the end-to-end scenarios could not be counted:\n${listed}`);
  }
  return `End-to-end scenarios: ${total}, each with a tag that says when it runs.`;
}

export function answersOfTheApisNotes(output: string): string[] {
  const notes: string[] = [];
  let document = "";
  for (const line of output.split("\n")) {
    document = announcedDocument.exec(line)?.[1] ?? document;
    const [, generated, passed] = generatedRequests.exec(line) ?? [];
    if (document && generated && passed) {
      notes.push(`Schemathesis: ${document}, ${generated} requests, ${passed} answered as documented.`);
    }
  }
  return notes;
}
