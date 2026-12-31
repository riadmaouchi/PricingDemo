import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { groupSummary } from "../src/testReports.ts";
import { migrationsReadNote } from "../src/summaryNotes.ts";

describe("what the summary of a group tells beside its tests", () => {
  it("counts the new migrations Squawk read", () => {
    assert.equal(migrationsReadNote(0), "Squawk: no new migration to read.");
    assert.match(migrationsReadNote(1), /^Squawk: 1 new migration read,/);
    assert.match(migrationsReadNote(2), /^Squawk: 2 new migrations read,/);
  });

  it("is written whether the group passed or not, and leaves no empty title", () => {
    assert.equal(groupSummary("contracts", true, "", [], [], [migrationsReadNote(0)]), "### ✅ contracts\n\nAlso checked:\n- Squawk: no new migration to read.\n");
    assert.match(groupSummary("contracts", false, "refused", [], [], [migrationsReadNote(2)]), /Also checked:\n- Squawk: 2 new migrations[^\n]*\n\n```\nrefused\n```/);
    assert.doesNotMatch(groupSummary("static", true, "", []), /Also checked/);
  });
});
