import { describe, expect, it } from "vitest";
import {
  adjustedPricing,
  amountOf,
  amountToWire,
  canHit,
  clientPriceOf,
  countdownFraction,
  deskRefusalOf,
  haltReasonShown,
  isMadeAgainstAScreen,
  isOpen,
  isSizeAdjusted,
  isStrategy,
  manualPriceToWire,
  maximumRejectionReasonLength,
  maximumVolatilityShift,
  millisecondsLeftToHit,
  passReasonOf,
  pricedLegsOf,
  rejectionReasonOf,
  rejectionReasonShown,
  shiftedVolatility,
  signedAmountToWire,
  tradeAgainstScreenMidOf,
  tradedAtOf,
  volatilityShiftOf,
  volatilityStep,
  volatilityTenth,
} from "./quoteStreams";
import { quoteStream } from "./quoteStreams.testkit";

describe("quote streams", () => {
  const now = 1_800_000_000_000;

  it("lets the client buy at the ask and sell at the bid", () => {
    const stream = quoteStream({ Bid: "3590", Ask: "3615" });

    expect(clientPriceOf(stream, "Buy")).toBe("3615");
    expect(clientPriceOf(stream, "Sell")).toBe("3590");
  });

  it("counts down the validity of the current quote", () => {
    const stream = quoteStream({ ValidUntilUnixMilliseconds: now + 1_500 });

    expect(millisecondsLeftToHit(stream, now)).toBe(1_500);
    expect(millisecondsLeftToHit(stream, now + 2_000)).toBe(0);
    expect(millisecondsLeftToHit(quoteStream({ Status: "Pulled", ValidUntilUnixMilliseconds: now + 1_500 }), now)).toBe(
      0,
    );
    expect(millisecondsLeftToHit(quoteStream({ ValidUntilUnixMilliseconds: null }), now)).toBe(0);
  });

  it("only lets the client hit a side that is priced and still valid", () => {
    const offeredOnly = quoteStream({ Bid: null, Ask: "2", ValidUntilUnixMilliseconds: now + 1_000 });

    expect(canHit(offeredOnly, "Buy", now)).toBe(true);
    expect(canHit(offeredOnly, "Sell", now)).toBe(false);
    expect(canHit(offeredOnly, "Buy", now + 1_000)).toBe(false);
  });

  it("knows which streams are still open", () => {
    expect(isOpen(quoteStream({ Status: "Streaming" }))).toBe(true);
    expect(isOpen(quoteStream({ Status: "Pulled" }))).toBe(true);
    expect(isOpen(quoteStream({ Status: "Accepted" }))).toBe(false);
    expect(isOpen(quoteStream({ Status: "Expired" }))).toBe(false);
  });

  it("reads exact amounts sent as text", () => {
    expect(amountOf("3590.25")).toBe(3590.25);
    expect(amountOf(null)).toBeNaN();
  });

  it.each([
    ["10", "10"],
    ["10,5", "10.5"],
    [" 1 000 ", "1000"],
    ["007.25", "7.25"],
    ["0.5", "0.5"],
  ])("turns the quantity %s typed in French into the exact amount %s", (typed, wire) => {
    expect(amountToWire(typed, "fr")).toBe(wire);
  });

  it.each(["", "0", "-1", "abc", "1.2.3", "1e3", "1,234.5", "1.234,5"])(
    "refuses the quantity %s typed in French",
    (typed) => {
      expect(amountToWire(typed, "fr")).toBeNull();
    },
  );

  it.each([
    ["10.5", "10.5"],
    ["1,234", "1234"],
    ["12,345.75", "12345.75"],
    [" 1 000 ", "1000"],
  ])("turns the amount %s typed in English into the exact amount %s", (typed, wire) => {
    expect(amountToWire(typed, "en")).toBe(wire);
  });

  it.each(["10,5", "1,23", "1,2345", "12,34,567", "1.234,5"])(
    "refuses the amount %s typed in English, where a comma only groups thousands",
    (typed) => {
      expect(amountToWire(typed, "en")).toBeNull();
    },
  );

  it("reads the same keys as different amounts depending on the trader's language", () => {
    expect(amountToWire("1,234", "fr")).toBe("1.234");
    expect(amountToWire("1,234", "en")).toBe("1234");
  });

  it("keeps a half spread of at least one tick and a bounded skew", () => {
    const stream = quoteStream({ HalfSpreadInTicks: 1, SkewInTicks: 49 });

    expect(adjustedPricing(stream, { halfSpreadInTicks: -1 })).toEqual({ halfSpreadInTicks: 1, skewInTicks: 49 });
    expect(adjustedPricing(stream, { halfSpreadInTicks: 2, skewInTicks: 5 })).toEqual({
      halfSpreadInTicks: 3,
      skewInTicks: 50,
    });
    expect(adjustedPricing(quoteStream({ SkewInTicks: -50 }), { skewInTicks: -1 }).skewInTicks).toBe(-50);
  });
});

describe("manual prices of a package", () => {
  const callSpread = quoteStream({
    StrategyName: "Risk reversal",
    Legs: [
      { OptionId: "put-55000", Strike: "55000", Right: "Put", Ratio: 1, Direction: "Buy", ExpiryDate: null },
      { OptionId: "call-65000", Strike: "65000", Right: "Call", Ratio: 1, Direction: "Sell", ExpiryDate: null },
    ],
  });

  it("may be below zero for a strategy but never for a single option", () => {
    expect(manualPriceToWire(callSpread, " −605,5 ", "fr")).toBe("-605.5");
    expect(manualPriceToWire(callSpread, "-1,605.5", "en")).toBe("-1605.5");
    expect(manualPriceToWire(callSpread, "12", "fr")).toBe("12");
    expect(manualPriceToWire(quoteStream(), "-605", "fr")).toBeNull();
    expect(manualPriceToWire(quoteStream(), "605", "en")).toBe("605");
  });

  it("refuses what is not an amount", () => {
    expect(signedAmountToWire("-", "fr")).toBeNull();
    expect(signedAmountToWire("--5", "fr")).toBeNull();
    expect(signedAmountToWire("-0", "en")).toBeNull();
  });

  it("tells a package from a single option", () => {
    expect(isStrategy(callSpread)).toBe(true);
    expect(isStrategy(quoteStream())).toBe(false);
  });
});

describe("halts of the desk", () => {
  it("words a halt reason the desk sends as a code, and keeps a reason a trader typed", () => {
    const translate = (key: string) => `[${key}]`;

    expect(haltReasonShown("reason:noTraderPresent", translate)).toBe("[blotter.haltReasons.noTraderPresent]");
    expect(haltReasonShown("reason:unknownCode", translate)).toBe("reason:unknownCode");
    expect(haltReasonShown("venue outage", translate)).toBe("venue outage");
    expect(haltReasonShown(null, translate)).toBe("");
  });
});

describe("refusals of the desk", () => {
  it("are recognised from the hub message and anything else stays a plain failure", () => {
    expect(deskRefusalOf("Refused: DeskHalted")).toBe("DeskHalted");
    expect(deskRefusalOf("Refused: PremiumTooLarge")).toBe("PremiumTooLarge");
    expect(deskRefusalOf("Refused: Unknown")).toBeNull();
    expect(deskRefusalOf("DeskHalted")).toBeNull();
    expect(deskRefusalOf("Some other failure")).toBeNull();
  });
});

describe("quote stream boundaries", () => {
  it("accepts a rejection reason from one character up to the maximum, trimmed", () => {
    expect(rejectionReasonOf("   ")).toBeNull();
    expect(rejectionReasonOf("  x ")).toBe("x");
    expect(rejectionReasonOf("r".repeat(maximumRejectionReasonLength))).toHaveLength(maximumRejectionReasonLength);
    expect(rejectionReasonOf("r".repeat(maximumRejectionReasonLength + 1))).toBeNull();
  });

  it("says a price is widened for size when either side is", () => {
    expect(isSizeAdjusted(quoteStream({ SizeTicksOnBid: 0, SizeTicksOnAsk: 0 }))).toBe(false);
    expect(isSizeAdjusted(quoteStream({ SizeTicksOnBid: 1, SizeTicksOnAsk: 0 }))).toBe(true);
    expect(isMadeAgainstAScreen(quoteStream({ ScreenBid: null, ScreenAsk: null }))).toBe(false);
    expect(isMadeAgainstAScreen(quoteStream({ ScreenBid: "3600", ScreenAsk: null }))).toBe(true);
    expect(isMadeAgainstAScreen(quoteStream({ ScreenBid: null, ScreenAsk: "3620" }))).toBe(true);
    expect(isSizeAdjusted(quoteStream({ SizeTicksOnBid: 0, SizeTicksOnAsk: 2 }))).toBe(true);
  });

  it("leaves no time to hit a price that is not streaming, even if it is still valid", () => {
    expect(millisecondsLeftToHit(quoteStream({ Status: "Pulled", ValidUntilUnixMilliseconds: 5_000 }), 1_000)).toBe(0);
    expect(millisecondsLeftToHit(quoteStream({ Status: "Streaming", ValidUntilUnixMilliseconds: 5_000 }), 1_000)).toBe(
      4_000,
    );
  });

  it("reads typed amounts with spaces, a decimal comma and a typographic minus", () => {
    expect(amountToWire(" 1 250,5 ", "fr")).toBe("1250.5");
    expect(signedAmountToWire(" −1 250,5 ", "fr")).toBe("-1250.5");
    expect(signedAmountToWire("- 12", "fr")).toBe("-12");
  });

  it("recognises every desk refusal, only when the hub says it refused", () => {
    expect(
      ["DeskHalted", "QuantityTooLarge", "TooManyOpenStreams", "PremiumTooLarge"].map((refusal) =>
        deskRefusalOf(`Refused: ${refusal}`),
      ),
    ).toEqual(["DeskHalted", "QuantityTooLarge", "TooManyOpenStreams", "PremiumTooLarge"]);
    expect(deskRefusalOf("Error: Refused: DeskHalted")).toBeNull();
    expect(deskRefusalOf("Refused: SomethingElse")).toBeNull();
  });
});

describe("volatility shift of a request", () => {
  it("moves by half points from the current shift and stays within twenty points", () => {
    const shifted = (current: number, change: number) => shiftedVolatility(current, change);

    expect(shifted(0, volatilityStep)).toBe(0.5);
    expect(shifted(1.2, volatilityStep)).toBe(1.5);
    expect(shiftedVolatility(0.2, volatilityTenth, volatilityTenth)).toBe(0.3);
    expect(shiftedVolatility(0.5, -volatilityTenth, volatilityTenth)).toBe(0.4);
    expect(shifted(19.5, 1)).toBe(maximumVolatilityShift);
    expect(shifted(-19.5, -1)).toBe(-maximumVolatilityShift);
    expect(volatilityShiftOf(quoteStream())).toBe(0);
    expect(
      volatilityShiftOf(
        quoteStream({
          DeskPricing: {
            VolatilityShift: -2.5,
            PricedWith: [],
            DeskDollarDeltaIfClientBuys: "0",
            DeskVegaIfClientBuys: "0",
          },
        }),
      ),
    ).toBe(-2.5);
  });

  it("names each priced leg after its own strike and right and falls back on the request option", () => {
    const leg = {
      TheoreticalValue: 100,
      ModelVolatility: 0.5,
      Vega: 10,
      Forward: 60400,
      SpotPrice: 60000,
      ParametersVersion: 3,
      VolatilitySource: "Parameters",
      CarrySource: "Parameters",
      MarketTheoreticalValue: 100,
      DeskMarksVersion: 0,
      ScreenBid: null,
      ScreenAsk: null,
    };
    const stream = quoteStream({
      Strike: "61000",
      Right: "Put",
      Legs: [{ OptionId: "option-2", Strike: "65000", Right: "Call", Ratio: 1, Direction: "Sell", ExpiryDate: null }],
      DeskPricing: {
        DeskDollarDeltaIfClientBuys: "0",
        DeskVegaIfClientBuys: "0",
        VolatilityShift: 0,
        PricedWith: [
          { ...leg, OptionId: "option-2" },
          { ...leg, OptionId: "unknown" },
        ],
      },
    });

    expect(pricedLegsOf(stream).map((priced) => priced.label)).toEqual(["65000 C", "61000 P"]);
    expect(pricedLegsOf(stream)[0]).toMatchObject({ theoreticalValue: 100, parametersVersion: 3, forward: 60400 });
    expect(pricedLegsOf(quoteStream())).toEqual([]);
  });

  it("turns the time left on a price into the share of its validity, never outside zero and one", () => {
    expect(countdownFraction(1_000, 2_000)).toBe(0.5);
    expect(countdownFraction(3_000, 2_000)).toBe(1);
    expect(countdownFraction(-5, 2_000)).toBe(0);
    expect(countdownFraction(1_000, 0)).toBe(0);
  });

  it("reads when a request traded from its latest trade decision", () => {
    const traded = quoteStream({
      Decisions: [
        { AtUnixMilliseconds: 1, DecidedBy: "client-1", Kind: "Requested", Detail: "" },
        { AtUnixMilliseconds: 5, DecidedBy: "client-1", Kind: "Traded", Detail: "" },
      ],
    });
    expect(tradedAtOf(traded)).toBe(5);
    expect(tradedAtOf(quoteStream())).toBeNull();
  });
});

describe("trade against the screen mid", () => {
  it("measures the trade price against the screen mid, and nothing without both or with an unreadable mid", () => {
    expect(tradeAgainstScreenMidOf(quoteStream({ TradePrice: "3612", ScreenMidAtTrade: "3605" }))).toBe(7);
    expect(tradeAgainstScreenMidOf(quoteStream({ TradePrice: null, ScreenMidAtTrade: "3605" }))).toBeNull();
    expect(tradeAgainstScreenMidOf(quoteStream({ TradePrice: "3612", ScreenMidAtTrade: null }))).toBeNull();
    expect(tradeAgainstScreenMidOf(quoteStream({ TradePrice: "3612", ScreenMidAtTrade: "unknown" }))).toBeNull();
  });

  it("sends a pass reason as a code each reader words in its own language, and shows any other reason as typed", () => {
    const words = (key: string) => `[${key}]`;

    expect(passReasonOf("marketTooFast")).toBe("reason:marketTooFast");
    expect(rejectionReasonShown("reason:marketTooFast", words)).toBe("[quotes.passReasons.marketTooFast]");
    expect(rejectionReasonShown("reason:unknown", words)).toBe("reason:unknown");
    expect(rejectionReasonShown("Size above our limit today", words)).toBe("Size above our limit today");
    expect(rejectionReasonShown(null, words)).toBe("");
  });
});
