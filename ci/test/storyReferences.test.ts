import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { storyReferencesVerdict } from "../src/storyReferences.ts";

describe("story references", () => {
  it("passes when every story matches a reference that was already there", () => {
    const verdict = storyReferencesVerdict(["kit-button--primary-day.png"], ["kit-button--primary-day.png"], 0, "");

    assert.deepEqual(verdict, { passed: true, written: [], message: "1 story references matched" });
  });

  it("fails and names the references it had to write, so they are committed from the reports", () => {
    const verdict = storyReferencesVerdict(
      ["kit-button--primary-day.png"],
      ["kit-button--primary-day.png", "kit-badge--primary-night.png", "kit-badge--primary-day.png", "notes.txt"],
      0,
      "",
    );

    assert.equal(verdict.passed, false);
    assert.deepEqual(verdict.written, ["kit-badge--primary-day.png", "kit-badge--primary-night.png"]);
    assert.match(verdict.message, /^2 story references written/);
  });

  it("fails with the output of Playwright when a story differs from its reference", () => {
    const verdict = storyReferencesVerdict(["a.png"], ["a.png"], 1, "1 failed: a differs");

    assert.equal(verdict.passed, false);
    assert.match(verdict.message, /story-differences[\s\S]*1 failed: a differs/);
  });
});
