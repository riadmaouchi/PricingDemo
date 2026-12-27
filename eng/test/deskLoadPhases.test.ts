import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { quotingBeside } from "../deskLoadPhases.ts";

describe("quoting beside other work", () => {
  it("compares each measure between the two halves of the load", () => {
    const lines = quotingBeside("backtests", {
      metrics: {
        "desk_rfs_first_quote{phase:quiet}": { "p(95)": 50.4 },
        "desk_rfs_first_quote{phase:accompanied}": { "p(95)": 61.5 },
        "desk_rfs_acceptance{phase:quiet}": { "p(95)": 17 },
        "desk_board_update_gap{phase:quiet}": { "p(95)": 1, "p(99)": 489 },
        "desk_board_update_gap{phase:accompanied}": { "p(95)": 2, "p(99)": 501 },
      },
    });

    assert.deepEqual(lines, [
      "first quote p95: 50 ms without them, 62 ms beside backtests",
      "acceptance p95: 17 ms without them, not measured beside backtests",
      "board update gap p99: 489 ms without them, 501 ms beside backtests",
    ]);
  });
});
