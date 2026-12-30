import { quoteStream } from "@pricing/desk-kit/quotes/quoteStreams.testkit";
import {
  asTyped,
  decimalsOf,
  inUnit,
  onTheTickOf,
  storedQuoteUnit,
  storeQuoteUnit,
  typedPriceOf,
  type UnitConversion,
  unitConversionOf,
  unitsOfferedBy,
} from "./quoteUnits";
import { pricedInVolatility } from "./quoteUnits.testkit";

const thirtyDaysBefore = Date.parse("2026-11-25T08:00:00Z");
const conversion = unitConversionOf(pricedInVolatility(), thirtyDaysBefore);

describe("the units a price is read and typed in", () => {
  it("offers the volatility and the underlying only once the request says what it was priced with", () => {
    expect(unitsOfferedBy(conversion)).toEqual(["volatility", "dollars", "underlying"]);
    expect(unitsOfferedBy(unitConversionOf(quoteStream(), thirtyDaysBefore))).toEqual(["dollars"]);
  });

  it("offers no volatility on a package, whose price may be negative", () => {
    const [leg] = quoteStream().Legs;
    const legs = leg ? [leg, { ...leg, OptionId: "option-2", Strike: "65000", Direction: "Sell" as const }] : [];
    const ofAPackage = unitConversionOf(pricedInVolatility({ Legs: legs }), thirtyDaysBefore);
    expect(unitsOfferedBy(ofAPackage)).toEqual(["dollars", "underlying"]);
    expect(typedPriceOf(ofAPackage, "bid", "-12", "dollars", "en")).toBe(-15);
    expect(typedPriceOf(ofAPackage, "ask", "-12", "dollars", "en")).toBe(-10);
  });

  it("reads a price in points of volatility and in the underlying", () => {
    expect(inUnit(conversion, 3393.977900405363, "volatility")).toBeCloseTo(50, 6);
    expect(inUnit(conversion, 3000, "underlying")).toBe(0.05);
    expect(inUnit(conversion, 3000, "dollars")).toBe(3000);
    expect(inUnit(conversion, null, "volatility")).toBeNull();
    const withoutPricing = unitConversionOf(quoteStream(), thirtyDaysBefore);
    expect(inUnit(withoutPricing, 3000, "volatility")).toBeNull();
    expect(inUnit(withoutPricing, 3000, "underlying")).toBeNull();
  });

  it("turns what is typed into a price on the tick, the bid down and the ask up", () => {
    expect(typedPriceOf(conversion, "bid", "55", "volatility", "en")).toBe(3730);
    expect(typedPriceOf(conversion, "ask", "55", "volatility", "en")).toBe(3735);
    expect(typedPriceOf(conversion, "bid", "0,05", "underlying", "fr")).toBe(3000);
    expect(typedPriceOf(conversion, "ask", "3,001", "dollars", "en")).toBe(3005);
  });

  it("gives no price for a text it cannot read, a price of zero or a unit it can no longer convert", () => {
    expect(typedPriceOf(conversion, "bid", "abc", "volatility", "en")).toBeNull();
    expect(typedPriceOf(conversion, "bid", "-5", "dollars", "en")).toBeNull();
    expect(typedPriceOf(conversion, "bid", "4", "dollars", "en")).toBeNull();
    const withoutPricing = unitConversionOf(quoteStream(), thirtyDaysBefore);
    expect(typedPriceOf(withoutPricing, "bid", "50", "volatility", "en")).toBeNull();
    expect(typedPriceOf(withoutPricing, "bid", "0.05", "underlying", "en")).toBeNull();
    const withoutTick: UnitConversion = { ...conversion, tick: Number.NaN };
    expect(typedPriceOf(withoutTick, "bid", "3000", "dollars", "en")).toBeNull();
  });

  it("writes a price as the trader types it in each language", () => {
    expect(asTyped(conversion, 3000, "underlying", "fr")).toBe("0,05000");
    expect(asTyped(conversion, 3393.977900405363, "volatility", "en")).toBe("50.00");
    expect(asTyped(conversion, null, "dollars", "en")).toBe("");
    expect(decimalsOf("dollars", 0.0001)).toBe(4);
  });

  it("keeps a price already on the tick", () => {
    expect(onTheTickOf("bid", 0.3, 0.1)).toBe(0.3);
    expect(onTheTickOf("ask", 0.3, 0.1)).toBe(0.3);
  });
});

describe("the unit a trader prefers", () => {
  afterEach(() => {
    vi.restoreAllMocks();
    window.localStorage.clear();
  });

  it("is the volatility until another one is chosen", () => {
    expect(storedQuoteUnit()).toBe("volatility");
    storeQuoteUnit("underlying");
    expect(storedQuoteUnit()).toBe("underlying");
    window.localStorage.setItem("pricing-desk.quote-unit", "euros");
    expect(storedQuoteUnit()).toBe("volatility");
  });

  it("is the volatility when the browser keeps nothing", () => {
    vi.spyOn(Storage.prototype, "getItem").mockImplementation(() => {
      throw new Error("blocked");
    });
    vi.spyOn(Storage.prototype, "setItem").mockImplementation(() => {
      throw new Error("blocked");
    });
    expect(() => storeQuoteUnit("dollars")).not.toThrow();
    expect(storedQuoteUnit()).toBe("volatility");
  });
});
