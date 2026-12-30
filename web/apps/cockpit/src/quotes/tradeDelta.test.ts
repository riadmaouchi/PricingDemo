import type { DeskQuotingMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { quoteStream } from "@pricing/desk-kit/quotes/quoteStreams.testkit";
import type { HedgeOrderMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { tradeDeltaOf, unitsStillWorkedOn } from "./tradeDelta";

const holding = (dollarDelta: string, underlyingSymbol = "BTC") =>
  ({
    Exposure: [{ UnderlyingSymbol: underlyingSymbol, DollarDelta: dollarDelta, VegaPerVolatilityPoint: "0" }],
  }) as DeskQuotingMessage;

const tradeOf = (side: "Buy" | "Sell" | null) =>
  quoteStream({
    UnderlyingSymbol: "BTC",
    TradeSide: side,
    DeskPricing: {
      VolatilityShift: 0,
      PricedWith: [],
      DeskDollarDeltaIfClientBuys: "-1000",
      DeskVegaIfClientBuys: "0",
    },
  });

const orderOf = (change: Partial<HedgeOrderMessage>) =>
  ({
    UnderlyingSymbol: "BTC",
    Side: "Buy",
    Units: "3",
    Filled: "1",
    State: "Working",
    ...change,
  }) as HedgeOrderMessage;

describe("tradeDeltaOf", () => {
  it("leaves to hedge what the trade brought, on the side the client took", () => {
    expect(tradeDeltaOf(tradeOf("Buy"), holding("-5000"))).toEqual({ traded: -1000, leftToHedge: -1000 });
    expect(tradeDeltaOf(tradeOf("Sell"), holding("5000"))).toEqual({ traded: 1000, leftToHedge: 1000 });
  });

  it("never leaves more than the desk still holds, nor anything once the desk holds the other way", () => {
    expect(tradeDeltaOf(tradeOf("Buy"), holding("-400"))?.leftToHedge).toBe(-400);
    expect(tradeDeltaOf(tradeOf("Buy"), holding("400"))?.leftToHedge).toBe(0);
    expect(tradeDeltaOf(tradeOf("Buy"), holding("-5000", "ETH"))?.leftToHedge).toBe(0);
  });

  it("counts the hedges still worked on as done", () => {
    expect(tradeDeltaOf(tradeOf("Buy"), holding("-1000"), 700)?.leftToHedge).toBe(-300);
    expect(tradeDeltaOf(tradeOf("Buy"), holding("-1000"), 1200)?.leftToHedge).toBe(0);
  });

  it("knows no delta without a trade, without the prices of the desk, or when the client took the hedge", () => {
    expect(tradeDeltaOf(tradeOf(null), holding("-1000"))).toBeNull();
    expect(tradeDeltaOf({ ...tradeOf("Buy"), DeskPricing: null }, holding("-1000"))).toBeNull();
    expect(
      tradeDeltaOf({ ...tradeOf("Buy"), DeltaHedge: { Side: "Buy", Units: "1", Price: "1000" } }, holding("-1000")),
    ).toBeNull();
  });
});

describe("unitsStillWorkedOn", () => {
  it("adds what the working and paused orders of the underlying have left, sales counted against purchases", () => {
    const orders = [
      orderOf({}),
      orderOf({ State: "Paused", Side: "Sell", Units: "10", Filled: "4" }),
      orderOf({ State: "Filled", Units: "50" }),
      orderOf({ UnderlyingSymbol: "ETH", Units: "70" }),
    ];

    expect(unitsStillWorkedOn("BTC", orders)).toBe(-4);
    expect(unitsStillWorkedOn("BTC", [])).toBe(0);
  });
});
