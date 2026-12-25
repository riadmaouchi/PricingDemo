import type { OwnRequest } from "./OwnTrades";
import { chainsNearExpiryOf, type PortfolioLine, portfolioOf } from "./portfolio";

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
  outcome: "Traded",
  tradeId: "t",
  tradeSide: "Buy",
  tradePrice: 100,
  rejectionReason: null,
  ...overrides,
});

describe("client portfolio", () => {
  it("pays the premium of the hundred units of each index contract, and still counts contracts", () => {
    const index = { underlyingSymbol: "SPX", legs: [{ ...leg("c-7400", 7_400, "Call"), underlyingSymbol: "SPX" }] };

    const portfolio = portfolioOf([request({ ...index, quantity: 2, tradePrice: 80 })], "2026-12-18");

    expect(portfolio.netPremiumPaid).toBe(16_000);
    expect(portfolio.lines.map((line) => line.netContracts)).toEqual([2]);
  });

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

describe("positions near their expiry", () => {
  const line = (overrides: Partial<PortfolioLine>): PortfolioLine => ({
    optionId: "o",
    underlyingSymbol: "BTC",
    expiryDate: "2026-12-04",
    strike: 60_000,
    right: "Call",
    netContracts: 1,
    isExpired: false,
    ...overrides,
  });
  const now = Date.UTC(2026, 11, 3, 10, 0, 0);

  it("lists each chain held that expires within a day, soonest first, with the hours left and its positions", () => {
    const near = chainsNearExpiryOf(
      {
        lines: [
          line({ optionId: "a" }),
          line({ optionId: "b", right: "Put" }),
          line({ optionId: "c", underlyingSymbol: "ETH" }),
          line({ optionId: "d", expiryDate: "2026-12-05" }),
          line({ optionId: "e", expiryDate: "2026-12-03" }),
          line({ optionId: "f", expiryDate: "2026-12-02", isExpired: true }),
        ],
        netPremiumPaid: 0,
        trades: 1,
      },
      now,
    );

    expect(near).toEqual([
      { underlyingSymbol: "BTC", expiryDate: "2026-12-04", hoursLeft: 22, positions: 2 },
      { underlyingSymbol: "ETH", expiryDate: "2026-12-04", hoursLeft: 22, positions: 1 },
    ]);
  });

  it("counts at least one hour left in the last minutes, and nothing a day and a minute before", () => {
    const cutoff = Date.UTC(2026, 11, 4, 8, 0, 0);
    const held = { lines: [line({})], netPremiumPaid: 0, trades: 1 };

    expect(chainsNearExpiryOf(held, cutoff - 60_000)[0]?.hoursLeft).toBe(1);
    expect(chainsNearExpiryOf(held, cutoff - 24 * 3_600_000)[0]?.hoursLeft).toBe(24);
    expect(chainsNearExpiryOf(held, cutoff - 24 * 3_600_000 - 60_000)).toEqual([]);
  });
});
