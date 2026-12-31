import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { median } from "../budget/stageBudget.ts";
import { lastMeasureOfEachDay, medianMinutesOfEachDay, publishedMeasuresIn, withMeasureOf } from "../src/qualityHistory.ts";

describe("history of the quality measures", () => {
  it("keeps one measure per day, the latest one, oldest day first", () => {
    const kept = [{ day: "2026-12-30", value: 88 }, { day: "2026-12-29", value: 87 }];

    assert.deepEqual(withMeasureOf("2026-12-30", 89, kept), [{ day: "2026-12-29", value: 87 }, { day: "2026-12-30", value: 89 }]);
    assert.deepEqual(withMeasureOf("2026-12-31", null, kept), [{ day: "2026-12-29", value: 87 }, { day: "2026-12-30", value: 88 }]);
  });

  it("reads the last analysis of each day and skips the ones without a value", () => {
    const analyses = [
      { date: "2026-12-14T18:00:00+0000", value: "82.5" },
      { date: "2026-12-13T20:38:39+0000", value: "81.6" },
      { date: "2026-12-14T09:00:00+0000", value: "82.0" },
      { date: "2026-12-15T09:00:00+0000" },
    ];

    assert.deepEqual(lastMeasureOfEachDay(analyses), [{ day: "2026-12-13", value: 81.6 }, { day: "2026-12-14", value: 82.5 }]);
  });

  it("takes the median duration of the runs started on a day", () => {
    const run = (startedAt: string, minutes: number) => ({ startedAt, endedAt: new Date(Date.parse(startedAt) + minutes * 60_000).toISOString() });

    assert.deepEqual(medianMinutesOfEachDay([run("2026-12-30T10:00:00Z", 12), run("2026-12-30T11:00:00Z", 90), run("2026-12-30T23:55:00Z", 14), run("2026-12-29T10:00:00Z", 8.26)], median), [
      { day: "2026-12-29", value: 8.3 },
      { day: "2026-12-30", value: 14 },
    ]);
  });

  it("starts empty when nothing was published, and refuses to publish over a history it could not read", () => {
    assert.deepEqual(publishedMeasuresIn({ status: 404, body: "not found" }), []);
    assert.deepEqual(publishedMeasuresIn({ status: 200, body: '{"mutationScore":[{"day":"2026-12-30","value":88}]}' }), [{ day: "2026-12-30", value: 88 }]);
    assert.throws(() => publishedMeasuresIn({ status: 503, body: "" }), /would lose it/);
    assert.throws(() => publishedMeasuresIn({ status: 200, body: "{}" }), /would lose it/);
  });
});
