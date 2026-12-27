import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { quotingBesideBacktests } from "../deskLoadPhases.ts";

describe("quoting beside backtests", () => {
  it("compares each measure between the two halves of the load", () => {
    const lines = quotingBesideBacktests({
      metrics: {
        "desk_rfs_first_quote{phase:quiet}": { "p(95)": 50.4 },
        "desk_rfs_first_quote{phase:backtests}": { "p(95)": 61.5 },
        "desk_rfs_acceptance{phase:quiet}": { "p(95)": 17 },
        "desk_board_update_gap{phase:quiet}": { "p(95)": 1, "p(99)": 489 },
        "desk_board_update_gap{phase:backtests}": { "p(95)": 2, "p(99)": 501 },
      },
    });

    assert.deepEqual(lines, [
      "first quote p95: 50 ms without a backtest, 62 ms beside them",
      "acceptance p95: 17 ms without a backtest, not measured beside them",
      "board update gap p99: 489 ms without a backtest, 501 ms beside them",
    ]);
  });
});
