import { quoteStream } from "@pricing/desk-kit/quotes/quoteStreams.testkit";
import {
  isPriceableAtAVolatility,
  priceAtVolatility,
  type ValueAtVolatility,
  valueAtVolatilityOf,
  volatilityAtPrice,
} from "./volatilityPricing";

const thirtyDays = 30 / 365;

const atTheMoney: ValueAtVolatility = {
  value: 3393.977900405363,
  volatility: 0.5,
  vega: 6776.340547979036,
  vegaVolatility: 0.5,
  forward: 60_000,
  strike: 60_000,
  yearsToExpiry: thirtyDays,
};
const farCall: ValueAtVolatility = {
  ...atTheMoney,
  value: 244.40954185869865,
  vega: 2255.5148017929027,
  strike: 75_000,
};
const lastDay: ValueAtVolatility = {
  ...atTheMoney,
  value: 626.429922267118,
  vega: 1252.7883359017733,
  yearsToExpiry: 1 / 365,
};

describe("the price of an option at another volatility", () => {
  it.each([
    ["at the money", atTheMoney, 0.55, 3732.7050180915207],
    ["far from the money", farCall, 0.8, 1330.3032149029054],
    ["on its last day", lastDay, 0.1, 125.28941695241883],
  ])("is the Black price %s", (_, known, volatility, blackPrice) => {
    expect(priceAtVolatility(known, volatility)).toBeCloseTo(blackPrice, 4);
    expect(volatilityAtPrice(known, blackPrice)).toBeCloseTo(volatility, 6);
  });

  it("is the value of the engine at the volatility of the engine", () => {
    expect(priceAtVolatility(atTheMoney, 0.5)).toBe(atTheMoney.value);
    expect(volatilityAtPrice(atTheMoney, atTheMoney.value)).toBeCloseTo(0.5, 9);
  });

  it("counts the vega where the engine measured it when the volatility of the request is shifted", () => {
    const shifted = { ...atTheMoney, value: 3732.7050180915207, volatility: 0.55 };
    expect(priceAtVolatility(shifted, 0.5)).toBeCloseTo(3393.977900405363, 4);
  });

  it("has no price at a volatility no market shows, and no volatility below the intrinsic value", () => {
    expect(priceAtVolatility(atTheMoney, 0)).toBeNull();
    expect(priceAtVolatility(atTheMoney, 6)).toBeNull();
    expect(priceAtVolatility(atTheMoney, Number.NaN)).toBeNull();
    expect(volatilityAtPrice(atTheMoney, null)).toBeNull();
    expect(volatilityAtPrice(atTheMoney, -5)).toBeNull();
    expect(volatilityAtPrice(atTheMoney, 60_000)).toBeNull();
    expect(volatilityAtPrice({ ...atTheMoney, forward: 80_000, value: 20_500, vega: 900 }, 15_000)).toBeNull();
  });
});

describe("what a request says of its volatility", () => {
  const leg = {
    OptionId: "option-1",
    TheoreticalValue: 3601.3,
    ModelVolatility: 0.52,
    Vega: 6800,
    Forward: 60_200,
    SpotPrice: 60_000,
    ParametersVersion: 1,
    VolatilitySource: "Smile",
    CarrySource: "PutCallParity",
    MarketTheoreticalValue: 3600,
    DeskMarksVersion: 0,
    ScreenBid: "3600",
    ScreenAsk: "3620",
  };
  const pricing = {
    VolatilityShift: 2,
    PricedWith: [leg],
    DeskDollarDeltaIfClientBuys: "0",
    DeskVegaIfClientBuys: "0",
  };
  const aYearBefore = Date.parse("2025-12-25T08:00:00Z");

  it("reads the option, its time to expiry and the volatility before the shift", () => {
    const known = valueAtVolatilityOf(quoteStream({ DeskPricing: pricing }), aYearBefore);
    expect(known).toEqual({
      value: 3601.3,
      volatility: 0.52,
      vega: 6800,
      vegaVolatility: 0.5,
      forward: 60_200,
      strike: 60_000,
      yearsToExpiry: 1,
    });
  });

  it("says nothing of a package, of a request not priced yet, of an expired option or without a vega", () => {
    const two = quoteStream().Legs.flatMap((only) => [only, { ...only, OptionId: "option-2" }]);
    expect(valueAtVolatilityOf(quoteStream({ DeskPricing: pricing, Legs: two }), aYearBefore)).toBeNull();
    expect(valueAtVolatilityOf(quoteStream(), aYearBefore)).toBeNull();
    expect(valueAtVolatilityOf(quoteStream({ DeskPricing: pricing }), Date.parse("2026-12-25T08:00:00Z"))).toBeNull();
    expect(isPriceableAtAVolatility({ ...atTheMoney, vega: 0 })).toBe(false);
    expect(isPriceableAtAVolatility({ ...atTheMoney, value: 0 })).toBe(false);
    expect(isPriceableAtAVolatility({ ...atTheMoney, forward: Number.NaN })).toBe(false);
  });
});
