import { areQuotable, packagePriceOf, requestOfTheLegAlone } from "./legPricing";
import { packagePricedInVolatility } from "./quoteUnits.testkit";

const riskReversal = [
  { Direction: "Buy", Ratio: 1 },
  { Direction: "Sell", Ratio: 2 },
];

describe("price of a package from its options", () => {
  it("buys at the bid what the client sells and sells at the ask what the client buys, by ratio", () => {
    expect(
      packagePriceOf(riskReversal, [
        { bid: 100, ask: 110 },
        { bid: 40, ask: 45 },
      ]),
    ).toEqual({ bid: 10, ask: 30 });
  });

  it("has no side while one of its options misses the price it needs", () => {
    expect(
      packagePriceOf(riskReversal, [
        { bid: 100, ask: 110 },
        { bid: 40, ask: null },
      ]),
    ).toEqual({ bid: null, ask: 30 });
    expect(packagePriceOf(riskReversal, [{ bid: 100, ask: 110 }])).toEqual({ bid: null, ask: null });
  });

  it("is quotable once each option has two positive prices, the bid below the ask", () => {
    expect(areQuotable([{ bid: 1, ask: 2 }])).toBe(true);
    for (const refused of [
      { bid: null, ask: 2 },
      { bid: 1, ask: null },
      { bid: 0, ask: 2 },
      { bid: 2, ask: 2 },
    ]) {
      expect(areQuotable([{ bid: 1, ask: 2 }, refused])).toBe(false);
    }
  });

  it("reads one option of the package as a request of its own, on its own expiry", () => {
    const calendar = packagePricedInVolatility([
      { optionId: "near", direction: "Sell", expiryDate: "2026-12-25" },
      { optionId: "far", direction: "Buy", expiryDate: "2027-01-29" },
    ]);
    const [near, far] = calendar.Legs;
    if (!near || !far) {
      throw new Error("the package has two legs");
    }

    expect(requestOfTheLegAlone(calendar, far)).toMatchObject({
      Legs: [],
      Strike: "60000",
      ExpiryDate: "2027-01-29",
      TheoreticalValue: 3393.977900405363,
      ScreenBid: "3370",
      ScreenAsk: "3430",
      DeskPricing: { PricedWith: [{ OptionId: "far" }] },
    });
    expect(
      requestOfTheLegAlone({ ...calendar, ExpiryDate: "2026-12-25" }, { ...near, ExpiryDate: null }).ExpiryDate,
    ).toBe("2026-12-25");
    expect(requestOfTheLegAlone({ ...calendar, DeskPricing: null }, near)).toMatchObject({
      TheoreticalValue: Number.NaN,
      ScreenBid: null,
      ScreenAsk: null,
      DeskPricing: null,
    });
  });
});
