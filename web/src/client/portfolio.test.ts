import type { OwnRequest } from "./OwnTrades";
import { portfolioOf } from "./portfolio";

const leg = (
  optionId: string,
  strike: number,
  right: string,
  direction = "Buy",
  ratio = 1,
  expiryDate = "2026-12-25",
) => ({
  optionId,
  underlyingSymbol: "BTC",
  expiryDate,
  strike,
  right,
  ratio,
  direction,
});

const request = (overrides: Partial<OwnRequest>): OwnRequest => ({
  requestId: "r",
  strategyName: "Single",
  underlyingSymbol: "BTC",
  legs: [leg("c-60", 60_000, "Call")],
  quantity: 1,
  requestedAt: "2026-12-17T10:00:00Z",
  settledAt: "2026-12-17T10:00:05Z",
  outcome: "Accepted",
  tradeId: "t",
  tradeSide: "Buy",
  tradePrice: 100,
  rejectionReason: null,
  ...overrides,
});

describe("client portfolio", () => {
  it("nets the contracts the client holds per option from its trades, legs and ratios included", () => {
    const portfolio = portfolioOf(
      [
        request({ quantity: 2 }),
        request({ tradeSide: "Sell", quantity: 0.5, tradePrice: 120 }),
        request({
          legs: [leg("c-60", 60_000, "Call", "Buy", 1), leg("c-65", 65_000, "Call", "Sell", 2)],
          tradeSide: "Sell",
          tradePrice: -20,
        }),
        request({ outcome: "Expired", tradeSide: null, tradePrice: null, quantity: 9 }),
        request({ legs: [leg("p-50", 50_000, "Put", "Buy", 1, "2026-12-01")] }),
      ],
      "2026-12-18",
    );

    expect(portfolio.lines.map((line) => [line.optionId, line.netContracts, line.isExpired])).toEqual([
      ["c-60", 0.5, false],
      ["c-65", 2, false],
      ["p-50", 1, true],
    ]);
    expect(portfolio.netPremiumPaid).toBe(200 - 60 + 20 + 100);
    expect(portfolio.trades).toBe(4);
  });

  it("forgets an option once its trades net to nothing", () => {
    const portfolio = portfolioOf([request({}), request({ tradeSide: "Sell" })], "2026-12-18");

    expect([portfolio.lines, portfolio.netPremiumPaid]).toEqual([[], 0]);
  });
});
