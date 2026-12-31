import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { groupSummary } from "../src/testReports.ts";
import { answersOfTheApisNotes, migrationsReadNote, scenariosPlayedNote } from "../src/summaryNotes.ts";

describe("what the summary of a group tells beside its tests", () => {
  it("counts the new migrations Squawk read", () => {
    assert.equal(migrationsReadNote(0), "Squawk: no new migration to read.");
    assert.match(migrationsReadNote(1), /^Squawk: 1 new migration read,/);
    assert.match(migrationsReadNote(2), /^Squawk: 2 new migrations read,/);
  });

  it("counts the end-to-end scenarios and refuses a list it cannot read", () => {
    assert.equal(scenariosPlayedNote("Listing tests:\nTotal: 67 tests in 20 files\n"), "End-to-end scenarios: 67, each with a tag that says when it runs.");
    assert.throws(() => scenariosPlayedNote("Error: no config"), /could not be counted/);
  });

  it("gives the requests sent to each API, the refused ones told by the difference", () => {
    const output = [
      "  12 generated, 12 passed",
      "Answers of positions-api against its document",
      "Test cases:",
      "  205 generated, 205 passed",
      "Answers of client-api against its document",
      "  591 generated, 588 passed, 3 failed",
    ].join("\n");

    assert.deepEqual(answersOfTheApisNotes(output), [
      "Schemathesis: positions-api, 205 requests, 205 answered as documented.",
      "Schemathesis: client-api, 591 requests, 588 answered as documented.",
    ]);
  });

  it("is written whether the group passed or not, and leaves no empty title", () => {
    assert.equal(groupSummary("contracts", true, "", [], [], [migrationsReadNote(0)]), "### ✅ contracts\n\nAlso checked:\n- Squawk: no new migration to read.\n");
    assert.match(groupSummary("contracts", false, "refused", [], [], [migrationsReadNote(2)]), /Also checked:\n- Squawk: 2 new migrations[^\n]*\n\n```\nrefused\n```/);
    assert.doesNotMatch(groupSummary("static", true, "", []), /Also checked/);
  });
});
