import { csvOf, exportFileNameOf, filteredBy } from "./activityExport";
import type { OwnRequest } from "./OwnTrades";

const traded: OwnRequest = {
  requestId: "r1",
  strategyName: "Call spread",
  underlyingSymbol: "BTC",
  legs: [
    {
      optionId: "o1",
      underlyingSymbol: "BTC",
      expiryDate: "2026-12-25",
      strike: 60000,
      right: "Call",
      ratio: 1,
      direction: "Buy",
    },
    {
      optionId: "o2",
      underlyingSymbol: "BTC",
      expiryDate: "2026-12-25",
      strike: 65000,
      right: "Call",
      ratio: 1,
      direction: "Sell",
    },
  ],
  quantity: 2,
  requestedAt: "2026-12-17T09:00:00Z",
  settledAt: "2026-12-17T09:01:00Z",
  outcome: "Traded",
  tradeId: "t1",
  tradeSide: "Buy",
  tradePrice: 1250.5,
  rejectionReason: null,
};

const declined: OwnRequest = {
  ...traded,
  requestId: "r2",
  outcome: "Rejected",
  tradeId: null,
  tradeSide: null,
  tradePrice: null,
  rejectionReason: 'size too large, "sorry"',
};

describe("client activity export", () => {
  it("keeps the requests of one outcome, or all of them", () => {
    expect(filteredBy([traded, declined], "Rejected")).toEqual([declined]);
    expect(filteredBy([traded, declined], "all")).toHaveLength(2);
    expect(filteredBy([traded, declined], "Expired")).toEqual([]);
  });

  it("writes one CSV line per request, quoting what a spreadsheet would split", () => {
    expect(csvOf([traded, declined]).split("\r\n")).toEqual([
      "settled_at,strategy,legs,quantity,outcome,side,price,trade_id,reason",
      "2026-12-17T09:01:00Z,Call spread,+1 BTC 2026-12-25 60000 Call / -1 BTC 2026-12-25 65000 Call,2,Traded,Buy,1250.5,t1,",
      '2026-12-17T09:01:00Z,Call spread,+1 BTC 2026-12-25 60000 Call / -1 BTC 2026-12-25 65000 Call,2,Rejected,,,,"size too large, ""sorry"""',
      "",
    ]);
  });

  it("names the file after the day", () => {
    expect(exportFileNameOf("2026-12-19")).toBe("my-trades-2026-12-19.csv");
  });

  it("writes a preset reason of the desk in words, never as its code", () => {
    const passed = { ...declined, rejectionReason: "reason:sizeTooLarge" };

    const [, line] = csvOf([passed], (reason) =>
      reason === "reason:sizeTooLarge" ? "Taille trop grande" : (reason ?? ""),
    ).split("\r\n");

    expect(line?.endsWith(",Taille trop grande")).toBe(true);
    expect(line).not.toContain("reason:");
  });
});
