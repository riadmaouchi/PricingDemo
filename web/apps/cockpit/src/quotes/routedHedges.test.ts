import { describe, expect, it } from "vitest";
import { hedgeOf, routedHedgeOf } from "./hedgeOrderMessages.testkit";
import { childOrderStateOf, isResent, routedHedgesOf, routingFiguresOf } from "./routedHedges";

describe("routedHedges", () => {
  it("keeps only the hedges that sent orders", () => {
    const withoutOrder = routedHedgeOf({ Orders: [] });

    expect(routedHedgesOf([hedgeOf(), withoutOrder, routedHedgeOf()])).toEqual([routedHedgeOf()]);
    expect(routedHedgesOf(null)).toEqual([]);
  });

  it("counts the orders sent, resent and refused, and adds up what routing saved", () => {
    const uncompared = routedHedgeOf({ BestVenue: null, SavedAgainstBestVenue: null });

    expect(routingFiguresOf([routedHedgeOf(), uncompared, routedHedgeOf({ SavedAgainstBestVenue: "-2.5" })])).toEqual({
      sent: 9,
      resent: 3,
      refused: 3,
      saved: 10,
    });
    expect(routingFiguresOf([uncompared]).saved).toBeNull();
  });

  it("tells an order resent when it left after the first ones", () => {
    const { Routing: routing } = routedHedgeOf();

    expect(routing.Orders.map((order) => isResent(order, routing))).toEqual([false, false, true]);
  });

  it("reads the state of an order and shows an unknown one as sent", () => {
    expect(["Rejected", "Unanswered", "Filled", "PartiallyFilled", "Elsewhere"].map(childOrderStateOf)).toEqual([
      "Rejected",
      "Unanswered",
      "Filled",
      "PartiallyFilled",
      "Sent",
    ]);
  });
});
