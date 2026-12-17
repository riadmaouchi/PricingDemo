import { kinksOf, type PayoffLeg, payoffAtExpiry, payoffSummaryOf, spotRangeOf } from "./payoff";

const call = (strike: number, direction: PayoffLeg["direction"] = "Buy", ratio = 1): PayoffLeg => ({
  strike,
  right: "Call",
  ratio,
  direction,
});
const put = (strike: number, direction: PayoffLeg["direction"] = "Buy", ratio = 1): PayoffLeg => ({
  strike,
  right: "Put",
  ratio,
  direction,
});

describe("payoff at expiry", () => {
  it("values a bought call less its premium, for every contract", () => {
    expect(payoffAtExpiry([call(60_000)], 2_000, 2, 70_000)).toBe(16_000);
    expect(payoffAtExpiry([call(60_000)], 2_000, 2, 50_000)).toBe(-4_000);
  });

  it("gives a bought call an unlimited gain, a loss limited to the premium and one breakeven", () => {
    expect(payoffSummaryOf([call(60_000)], 2_000, 1)).toEqual({ maxGain: null, maxLoss: -2_000, breakevens: [62_000] });
  });

  it("gives a sold call an unlimited loss", () => {
    expect(payoffSummaryOf([call(60_000, "Sell")], -2_000, 1)).toEqual({
      maxGain: 2_000,
      maxLoss: null,
      breakevens: [62_000],
    });
  });

  it("bounds both sides of a call spread", () => {
    expect(payoffSummaryOf([call(60_000), call(65_000, "Sell")], 1_500, 1)).toEqual({
      maxGain: 3_500,
      maxLoss: -1_500,
      breakevens: [61_500],
    });
  });

  it("finds the two breakevens of a straddle and its gain when the spot goes to zero", () => {
    expect(payoffSummaryOf([call(60_000), put(60_000)], 5_000, 1)).toEqual({
      maxGain: null,
      maxLoss: -5_000,
      breakevens: [55_000, 65_000],
    });
  });

  it("bounds a butterfly with two breakevens", () => {
    const butterfly = [call(55_000), call(60_000, "Sell", 2), call(65_000)];
    expect(payoffSummaryOf(butterfly, 1_000, 1)).toEqual({
      maxGain: 4_000,
      maxLoss: -1_000,
      breakevens: [56_000, 64_000],
    });
  });

  it("reads a structure without premium as its shape, breaking even on its strikes", () => {
    expect(payoffSummaryOf([put(60_000)], 0, 1)).toEqual({ maxGain: 60_000, maxLoss: 0, breakevens: [60_000] });
  });

  it("draws the chart around the strikes", () => {
    expect(kinksOf([call(65_000), put(60_000), call(60_000)])).toEqual([0, 60_000, 65_000]);
    expect(spotRangeOf([call(60_000), call(65_000)])).toEqual([50_250, 74_750]);
    expect(spotRangeOf([call(40_000), call(80_000)])).toEqual([16_000, 104_000]);
    expect(spotRangeOf([call(100)])).toEqual([85, 115]);
  });
});
