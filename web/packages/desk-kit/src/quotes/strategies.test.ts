import { describe, expect, it } from "vitest";
import type { QuotedOptionRequest } from "./quoteStreams";
import { availableStrategyKinds, describeLegs, strategyLegsOf, strategyNames } from "./strategies";

const chainStrikes = [65_000, 55_000, 60_000].map((strike) => ({
  strike,
  callOptionId: `call-${strike}`,
  putOptionId: `put-${strike}`,
}));

const call60: QuotedOptionRequest = {
  optionId: "call-60000",
  underlyingSymbol: "BTC",
  expiryDate: "2026-12-25",
  strike: 60_000,
  right: "Call",
  chainStrikes,
};

describe("strategies built from the clicked strike", () => {
  it("buys the clicked call and sells the next strike up for a call spread", () => {
    expect(strategyLegsOf("CallSpread", call60)).toEqual([
      { optionId: "call-60000", strike: 60_000, right: "Call", ratio: 1, direction: "Buy" },
      { optionId: "call-65000", strike: 65_000, right: "Call", ratio: 1, direction: "Sell" },
    ]);
  });

  it("buys the put at the strike and sells the next strike down for a put spread", () => {
    expect(strategyLegsOf("PutSpread", call60)?.map((leg) => [leg.optionId, leg.direction])).toEqual([
      ["put-60000", "Buy"],
      ["put-55000", "Sell"],
    ]);
  });

  it("buys both rights at the strike for a straddle and around it for a strangle", () => {
    expect(strategyLegsOf("Straddle", call60)?.map((leg) => leg.optionId)).toEqual(["call-60000", "put-60000"]);
    expect(strategyLegsOf("Strangle", call60)?.map((leg) => leg.optionId)).toEqual(["put-55000", "call-65000"]);
  });

  it("sells two of the clicked right at the body of a butterfly", () => {
    expect(strategyLegsOf("Butterfly", call60)?.map((leg) => [leg.strike, leg.ratio, leg.direction])).toEqual([
      [55_000, 1, "Buy"],
      [60_000, 2, "Sell"],
      [65_000, 1, "Buy"],
    ]);
  });

  it("offers only the strategies whose neighbouring strikes are listed", () => {
    expect(availableStrategyKinds({ ...call60, optionId: "call-65000", strike: 65_000 })).toEqual([
      "Option",
      "PutSpread",
      "Straddle",
    ]);
    const { chainStrikes: _unknownChain, ...withoutChain } = call60;
    expect(availableStrategyKinds(withoutChain)).toEqual([]);
  });

  it("leaves out a strategy when a leg is not listed on the chain", () => {
    const withoutUpperCall = chainStrikes.map((listed) =>
      listed.strike === 65_000 ? { ...listed, callOptionId: null } : listed,
    );

    expect(strategyLegsOf("CallSpread", { ...call60, chainStrikes: withoutUpperCall })).toBeNull();
  });

  it("describes legs with their direction, ratio, strike and right", () => {
    expect(describeLegs(strategyLegsOf("Butterfly", call60) ?? [], (strike) => String(strike / 1000))).toBe(
      "+1 55 C / −2 60 C / +1 65 C",
    );
  });

  it("sells the clicked option and buys it at the later expiry for a calendar, only once that option is known", () => {
    const later = { optionId: "call-60000-jan", expiryDate: "2027-01-29" };

    expect(strategyLegsOf("Calendar", call60)).toBeNull();
    expect(
      strategyLegsOf("Calendar", call60, later)?.map((leg) => [leg.optionId, leg.direction, leg.expiryDate]),
    ).toEqual([
      ["call-60000", "Sell", "2026-12-25"],
      ["call-60000-jan", "Buy", "2027-01-29"],
    ]);
    expect(availableStrategyKinds(call60, later)).toContain("Calendar");
  });

  it("names the expiry of each leg only when they differ", () => {
    const legs = [
      { strike: 60_000, right: "Call", ratio: 1, direction: "Sell", expiryDate: "2026-12-25" },
      { strike: 60_000, right: "Call", ratio: 1, direction: "Buy", expiryDate: "2027-01-29" },
    ];

    expect(describeLegs(legs, String, (expiryDate) => expiryDate.slice(5))).toBe("−1 12-25 60000 C / +1 01-29 60000 C");
    expect(
      describeLegs(
        legs.map((leg) => ({ ...leg, expiryDate: "2026-12-25" })),
        String,
      ),
    ).toBe("−1 60000 C / +1 60000 C");
  });
});

describe("every leg of a strategy", () => {
  const leg = (strike: number, right: "Call" | "Put", direction: "Buy" | "Sell") => ({
    optionId: `${right.toLowerCase()}-${strike}`,
    strike,
    right,
    ratio: 1,
    direction,
  });

  it("carries its option, strike, right, ratio and direction", () => {
    expect(strategyLegsOf("Option", call60)).toEqual([leg(60_000, "Call", "Buy")]);
    expect(strategyLegsOf("PutSpread", call60)).toEqual([leg(60_000, "Put", "Buy"), leg(55_000, "Put", "Sell")]);
    expect(strategyLegsOf("Straddle", call60)).toEqual([leg(60_000, "Call", "Buy"), leg(60_000, "Put", "Buy")]);
    expect(strategyLegsOf("Strangle", call60)).toEqual([leg(55_000, "Put", "Buy"), leg(65_000, "Call", "Buy")]);
  });

  it("still lets the lowest strike be traded alone, and nothing on a strike the chain does not list", () => {
    const lowest = { ...call60, optionId: "call-55000", strike: 55_000 };

    expect(strategyLegsOf("Option", lowest)).toEqual([{ ...leg(55_000, "Call", "Buy") }]);
    expect(strategyLegsOf("PutSpread", lowest)).toBeNull();
    expect(strategyLegsOf("Option", { ...call60, strike: 62_500 })).toBeNull();
  });

  it("is named the way the desk says it", () => {
    expect(strategyNames).toMatchObject({
      Option: "Option",
      CallSpread: "Call spread",
      PutSpread: "Put spread",
      Straddle: "Straddle",
      Strangle: "Strangle",
      Butterfly: "Butterfly",
    });
  });

  it("names each expiry as listed by default, and only on the legs that have one", () => {
    const legs = [
      { strike: 60_000, right: "Call", ratio: 1, direction: "Sell" },
      { strike: 60_000, right: "Call", ratio: 1, direction: "Buy", expiryDate: "2027-01-29" },
    ];

    expect(describeLegs(legs, String)).toBe("−1 60000 C / +1 2027-01-29 60000 C");
  });
});
