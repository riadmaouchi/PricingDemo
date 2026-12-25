import { describe, expect, it } from "vitest";
import { executionQualityOf } from "./executionReport";
import type { OwnRequest } from "./OwnTrades";

const now = Date.parse("2026-12-21T12:00:00Z");

function traded(overrides: Partial<OwnRequest>): OwnRequest {
  return {
    requestId: "request-1",
    strategyName: "Option",
    underlyingSymbol: "BTC",
    legs: [],
    quantity: 2,
    requestedAt: "2026-12-21T10:59:00Z",
    settledAt: "2026-12-21T11:00:00Z",
    outcome: "Traded",
    tradeId: "trade-1",
    tradeSide: "Buy",
    tradePrice: 3_010,
    rejectionReason: null,
    screenMidAtTrade: 3_000,
    ...overrides,
  };
}

describe("execution quality of a client", () => {
  it("measures each trade against the screen mid it was priced against, a buy below the mid and a sell above it saving", () => {
    const [week, month] = executionQualityOf(
      [
        traded({}),
        traded({ tradeSide: "Sell", tradePrice: 3_005, quantity: 1 }),
        traded({ tradePrice: 2_990, quantity: 3, settledAt: "2026-12-01T11:00:00Z" }),
      ],
      now,
    );

    expect(week).toEqual({ days: 7, trades: 2, savedAgainstMid: -20 + 5, atOrBetterThanMid: 0.5 });
    expect(month).toEqual({ days: 30, trades: 3, savedAgainstMid: -20 + 5 + 30, atOrBetterThanMid: 2 / 3 });
  });

  it("counts a hundred units per index contract in what the client saved", () => {
    const [week] = executionQualityOf([traded({ underlyingSymbol: "SPX", tradePrice: 2_999 })], now);

    expect(week?.savedAgainstMid).toBe(200);
  });

  it("leaves out what was not traded, a trade without a screen mid, older trades and trades from the future", () => {
    const windows = executionQualityOf(
      [
        traded({ outcome: "Rejected" }),
        traded({ screenMidAtTrade: null }),
        traded({ screenMidAtTrade: undefined }),
        traded({ tradePrice: null }),
        traded({ tradeSide: null }),
        traded({ settledAt: "2026-10-01T11:00:00Z" }),
        traded({ settledAt: "2026-12-22T11:00:00Z" }),
      ],
      now,
    );

    expect(windows).toEqual([
      { days: 7, trades: 0, savedAgainstMid: 0, atOrBetterThanMid: 0 },
      { days: 30, trades: 0, savedAgainstMid: 0, atOrBetterThanMid: 0 },
    ]);
  });

  it("counts a trade at the mid as at or better than the mid", () => {
    expect(executionQualityOf([traded({ tradePrice: 3_000 })], now)[0]?.atOrBetterThanMid).toBe(1);
  });
});
