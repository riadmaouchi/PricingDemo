import { quoteStream } from "@pricing/desk-kit/quotes/quoteStreams.testkit";
import { shortcutPricesOf } from "./priceShortcuts";

const quoted = quoteStream({
  TickSize: "0.5",
  TheoreticalValue: 100.2,
  ScreenBid: "98.5",
  ScreenAsk: "101.5",
  HalfSpreadInTicks: 2,
});

describe("price shortcuts", () => {
  it("joins the best market of the screen", () => {
    expect(shortcutPricesOf(quoted, "joinTheMarket", "en")).toEqual({ bid: "98.5", ask: "101.5" });
  });

  it("improves the screen by one tick on each side", () => {
    expect(shortcutPricesOf(quoted, "improveByATick", "en")).toEqual({ bid: "99.0", ask: "101.0" });
  });

  it("quotes the desk fair rounded to the tick, widened by the half spread, in the trader's notation", () => {
    expect(shortcutPricesOf(quoted, "aroundTheFair", "en")).toEqual({ bid: "99.0", ask: "101.5" });
    expect(shortcutPricesOf(quoted, "aroundTheFair", "fr")).toEqual({ bid: "99,0", ask: "101,5" });
  });

  it("never bids above nor offers below the desk fair, which the quote stream would refuse", () => {
    const tight = quoteStream({
      TickSize: "0.5",
      TheoreticalValue: 100.2,
      ScreenBid: "100",
      ScreenAsk: "100.5",
      HalfSpreadInTicks: 1,
    });

    expect(shortcutPricesOf(tight, "improveByATick", "en")).toEqual({ bid: "100.0", ask: "100.5" });
  });

  it("falls back on the fair without a screen and leaves the bid empty when it would not be positive", () => {
    const unscreened = quoteStream({
      TickSize: "1",
      TheoreticalValue: 1.4,
      ScreenBid: null,
      ScreenAsk: null,
      HalfSpreadInTicks: 3,
    });

    expect(shortcutPricesOf(unscreened, "joinTheMarket", "en")).toEqual({ bid: "", ask: "5" });
    expect(shortcutPricesOf(quoteStream({ TickSize: "0", TheoreticalValue: 1 }), "aroundTheFair", "en")).toBeNull();
    expect(
      shortcutPricesOf(quoteStream({ TickSize: "1", TheoreticalValue: Number.NaN }), "aroundTheFair", "en"),
    ).toBeNull();
  });
});
