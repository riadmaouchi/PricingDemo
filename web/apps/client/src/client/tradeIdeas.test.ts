import { buildStrikeRows } from "@pricing/desk-kit/chains/strikeRows";
import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { type PayoffMarket, payoffMarketOf } from "@pricing/desk-kit/quotes/payoffAhead";
import { describe, expect, it } from "vitest";
import { boardOfAnExpectation, simpleTradeInstant } from "./simpleTradeMarket.testkit";
import { contractsWithin, type MarketView, requestOf, targetsOf, tradeIdeasOf } from "./tradeIdeas";

const board = boardOfAnExpectation();
const ideasOn = (view: MarketView, target: number, budget = 1_000, on: TraderBoard = board) =>
  tradeIdeasOf({
    board: on,
    rows: buildStrikeRows(on),
    market: payoffMarketOf(on, simpleTradeInstant) as PayoffMarket,
    view,
    target,
    budget,
  });
const legsOf = (view: MarketView, target: number) =>
  ideasOn(view, target).map((idea) => [
    idea.name,
    ...idea.legs.map((leg) => `${leg.direction === "Buy" ? "+" : "-"}${leg.optionId}`),
  ]);

describe("ways to trade what a client expects", () => {
  it("follow the rise, the fall or the move to the price expected", () => {
    expect(legsOf("up", 69_000)).toEqual([
      ["call", "+c-60000"],
      ["callSpread", "+c-60000", "-c-70000"],
      ["farCall", "+c-65000"],
    ]);
    expect(legsOf("down", 51_000)).toEqual([
      ["put", "+p-60000"],
      ["putSpread", "+p-60000", "-p-50000"],
      ["farPut", "+p-55000"],
    ]);
    expect(legsOf("move", 70_000)).toEqual([
      ["straddle", "+c-60000", "+p-60000"],
      ["strangle", "+p-55000", "+c-65000"],
    ]);
  });

  it("cap a spread on the other side of the money even for a price expected close to it", () => {
    expect(legsOf("up", 60_200)[1]).toEqual(["callSpread", "+c-60000", "-c-65000"]);
    expect(legsOf("down", 60_000)[1]).toEqual(["putSpread", "+p-60000", "-p-55000"]);
  });

  it("cost no more than the budget, which is the most that can be lost", () => {
    for (const idea of ideasOn("up", 69_000)) {
      expect(idea.cost).toBeLessThanOrEqual(1_000);
      expect(idea.cost).toBeGreaterThan(600);
      expect(idea.cost).toBeCloseTo(idea.premium * idea.contracts, 6);
      expect(idea.chance).toBeGreaterThan(0.1);
      expect(idea.chance).toBeLessThan(0.5);
    }
    const [call] = ideasOn("up", 69_000);
    expect(call?.gainAtTheTarget).toBeCloseTo((call?.contracts ?? 0) * (9_000 - (call?.premium ?? 0)), 6);
  });

  it("tell the smaller gain of the two sides when the price only has to move", () => {
    expect(targetsOf("move", 70_000, 60_000)).toEqual([70_000, 50_000]);
    expect(targetsOf("move", 130_000, 60_000)).toEqual([130_000, 0]);
    expect(targetsOf("up", 70_000, 60_000)).toEqual([70_000]);
    const [straddle] = ideasOn("move", 70_100);
    expect(straddle?.gainAtTheTarget).toBeCloseTo((straddle?.contracts ?? 0) * (9_900 - (straddle?.premium ?? 0)), 6);
  });

  it("tell the smallest budget when the one given buys nothing", () => {
    const [call] = ideasOn("up", 69_000, 5);

    expect(call).toMatchObject({ contracts: 0, cost: 0 });
    expect(call?.smallestBudget).toBeCloseTo((call?.premium ?? 0) / 100, 6);
    expect(ideasOn("up", 69_000, Number.NaN)[0]?.contracts).toBe(0);
  });

  it("leave out an option without a price or a side the chain does not list", () => {
    const unpriced = boardOfAnExpectation({ Measures: board.Measures.map((values) => values.map(() => Number.NaN)) });
    expect(
      tradeIdeasOf({
        board: unpriced,
        rows: buildStrikeRows(unpriced),
        market: payoffMarketOf(board, simpleTradeInstant) as PayoffMarket,
        view: "up",
        target: 69_000,
        budget: 1_000,
      }),
    ).toEqual([]);
    expect(
      tradeIdeasOf({
        board,
        rows: buildStrikeRows(board).filter((row) => row.strike <= 60_000),
        market: payoffMarketOf(board, simpleTradeInstant) as PayoffMarket,
        view: "up",
        target: 69_000,
        budget: 1_000,
      }).map((idea) => idea.name),
    ).toEqual(["call"]);
  });

  it("round the quantity down to two figures, and to whole contracts of an index", () => {
    expect([1_000, 299, 12, 9].map((budget) => contractsWithin(budget, 1_000, "BTC"))).toEqual([1, 0.29, 0.01, 0]);
    expect(contractsWithin(123_456, 1, "BTC")).toBe(120_000);
    expect(contractsWithin(2_900, 1_000, "SPX")).toBe(2);
    expect(contractsWithin(900, 1_000, "SPX")).toBe(0);
    expect(contractsWithin(900, 0, "BTC")).toBe(0);
  });

  it("fill the ticket with their options, side and quantity", () => {
    const rows = buildStrikeRows(board);
    const [call, spread] = ideasOn("up", 69_000);
    const [asked, askedSpread] = [call, spread].map((idea) => (idea ? requestOf(idea, board, rows) : null));

    expect(asked).toMatchObject({
      optionId: "c-60000",
      right: "Call",
      side: "Buy",
      asked: { side: "Buy", contracts: call?.contracts },
    });
    expect(asked?.strategy).toBeUndefined();
    expect(askedSpread?.strategy).toEqual({ kind: "CallSpread", legs: spread?.legs });
    expect(requestOf({ ...(ideasOn("down", 51_000)[0] as NonNullable<typeof call>) }, board, rows)?.right).toBe("Put");
    expect(requestOf({ ...(call as NonNullable<typeof call>), legs: [] }, board, rows)).toBeNull();
  });
});
