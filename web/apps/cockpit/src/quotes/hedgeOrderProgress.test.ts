import { hedgeOrderOf } from "./hedgeOrderMessages.testkit";
import {
  allowsHedgeOrder,
  filledShareOf,
  hedgeDurationOf,
  hedgeOrdersShownOf,
  participationRateOf,
  shownHedgeOrders,
  slippageInBasisPointsOf,
} from "./hedgeOrderProgress";

describe("hedge orders", () => {
  it("shows working and paused orders first, then the latest finished ones, at most five", () => {
    const orders = [
      hedgeOrderOf({ OrderId: "done-1", State: "Done" }),
      hedgeOrderOf({ OrderId: "working-1" }),
      hedgeOrderOf({ OrderId: "cancelled-1", State: "Cancelled" }),
      hedgeOrderOf({ OrderId: "paused-1", State: "Paused" }),
      hedgeOrderOf({ OrderId: "expired-1", State: "Expired" }),
      hedgeOrderOf({ OrderId: "done-2", State: "Done" }),
    ];

    expect(hedgeOrdersShownOf(orders).map((order) => order.OrderId)).toEqual([
      "working-1",
      "paused-1",
      "done-1",
      "cancelled-1",
      "expired-1",
    ]);
    expect(shownHedgeOrders).toBe(5);
  });

  it("measures the share filled, never beyond the whole and nothing for an order without units", () => {
    expect(filledShareOf(hedgeOrderOf({ Units: "2", Filled: "0.5" }))).toBe(0.25);
    expect(filledShareOf(hedgeOrderOf({ Units: "2", Filled: "3" }))).toBe(1);
    expect(filledShareOf(hedgeOrderOf({ Units: "0", Filled: "0" }))).toBe(0);
  });

  it("tells the slippage against the TWAP in basis points, positive when the desk paid more or sold for less", () => {
    expect(
      slippageInBasisPointsOf(hedgeOrderOf({ Side: "Buy", AveragePrice: "50050", TimeWeightedPrice: "50000" })),
    ).toBe(10);
    expect(
      slippageInBasisPointsOf(hedgeOrderOf({ Side: "Sell", AveragePrice: "50050", TimeWeightedPrice: "50000" })),
    ).toBe(-10);
    expect(
      slippageInBasisPointsOf(hedgeOrderOf({ Side: "Sell", AveragePrice: "49975", TimeWeightedPrice: "50000" })),
    ).toBe(5);
    expect(
      slippageInBasisPointsOf(hedgeOrderOf({ Side: "Buy", AveragePrice: "50001.23", TimeWeightedPrice: "50000" })),
    ).toBe(0.2);
    expect(slippageInBasisPointsOf(hedgeOrderOf({ AveragePrice: null, TimeWeightedPrice: "50000" }))).toBeNull();
    expect(slippageInBasisPointsOf(hedgeOrderOf({ AveragePrice: "50000", TimeWeightedPrice: null }))).toBeNull();
    expect(slippageInBasisPointsOf(hedgeOrderOf({ AveragePrice: "50000", TimeWeightedPrice: "0" }))).toBeNull();
  });

  it("allows only the actions the server listed", () => {
    const paused = hedgeOrderOf({ State: "Paused", Actions: ["Resume", "Cancel"] });

    expect(allowsHedgeOrder(paused, "Resume")).toBe(true);
    expect(allowsHedgeOrder(paused, "Pause")).toBe(false);
  });

  it("reads a share of the volume in percent, above nothing and at most half, in the language of the trader", () => {
    expect(participationRateOf("10", "en")).toBe("0.1");
    expect(participationRateOf("12,5", "fr")).toBe("0.125");
    expect(participationRateOf("50", "en")).toBe("0.5");
    expect(participationRateOf("0.5", "en")).toBe("0.005");
    expect(participationRateOf("50.1", "en")).toBeNull();
    expect(participationRateOf("0", "en")).toBeNull();
    expect(participationRateOf("0.00001", "en")).toBeNull();
    expect(participationRateOf("a tenth", "en")).toBeNull();
  });

  it("reads a duration of whole minutes from one minute to a day", () => {
    expect(hedgeDurationOf(" 30 ")).toBe(30);
    expect(hedgeDurationOf("1")).toBe(1);
    expect(hedgeDurationOf("1440")).toBe(1440);
    expect(hedgeDurationOf("0")).toBeNull();
    expect(hedgeDurationOf("1441")).toBeNull();
    expect(hedgeDurationOf("2.5")).toBeNull();
    expect(hedgeDurationOf("")).toBeNull();
    expect(hedgeDurationOf("-5")).toBeNull();
  });
});
