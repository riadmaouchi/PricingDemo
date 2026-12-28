import { describe, expect, it } from "vitest";
import { type ClientProfitLine, clientProfitsPath, profitByTierOf } from "./clientProfits";

const lineOf = (overrides: Partial<ClientProfitLine>): ClientProfitLine => ({
  clientId: "ada",
  trades: 20,
  measuredTrades: 20,
  marginAtTrade: 1_000,
  marketMove: -400,
  tradedDollarDelta: 2_000_000,
  ...overrides,
});

describe("profit by client tier", () => {
  it("asks for the period ending now", () => {
    expect(clientProfitsPath(Date.UTC(2026, 11, 28), 7)).toBe(
      "/api/request-history/client-profits?settledFrom=2026-12-21T00%3A00%3A00.000Z&settledBefore=2026-12-28T00%3A00%3A00.000Z",
    );
  });

  it("takes the market move and the cost of hedging off the margin, and tells the spread that breaks even", () => {
    const [tier] = profitByTierOf([lineOf({})], new Map(), 5);

    expect(tier?.tier).toBeNull();
    expect(tier?.total).toEqual({
      name: "",
      trades: 20,
      measuredTrades: 20,
      margin: 1_000,
      marketMove: -400,
      hedgeCost: 1_000,
      profit: -400,
      breakEvenSpreadFactor: 1.4,
    });
    expect(tier?.clients).toEqual([{ ...tier?.total, name: "ada" }]);
  });

  it("adds up the clients of a tier and shows what loses the most first", () => {
    const tiers = profitByTierOf(
      [
        lineOf({ clientId: "ada" }),
        lineOf({ clientId: "bob", marketMove: -900 }),
        lineOf({ clientId: "cyd", marketMove: 5_000 }),
      ],
      new Map([
        ["ada", "Gold"],
        ["bob", "Gold"],
      ]),
      5,
    );

    expect(tiers.map(({ tier, total }) => [tier, total.trades, total.profit])).toEqual([
      ["Gold", 40, -1_300],
      [null, 20, 5_000],
    ]);
    expect(tiers[0]?.clients.map((client) => client.name)).toEqual(["bob", "ada"]);
  });

  it("proposes no spread on too few measured trades nor without a margin, and never a negative one", () => {
    const factorOf = (overrides: Partial<ClientProfitLine>) =>
      profitByTierOf([lineOf(overrides)], new Map(), 5)[0]?.total.breakEvenSpreadFactor;

    expect(factorOf({ measuredTrades: 19 })).toBeNull();
    expect(factorOf({ marginAtTrade: 0 })).toBeNull();
    expect(factorOf({ marginAtTrade: -10 })).toBeNull();
    expect(factorOf({ marketMove: 5_000 })).toBe(0);
  });
});
