import { describe, expect, it } from "vitest";
import type { PayoffLeg } from "./payoff";
import { payoffSentenceOf } from "./payoffSentence";

const call = (strike: number, direction: "Buy" | "Sell" = "Buy", ratio = 1): PayoffLeg => ({
  strike,
  right: "Call",
  ratio,
  direction,
});
const put = (strike: number, direction: "Buy" | "Sell" = "Buy", ratio = 1): PayoffLeg => ({
  strike,
  right: "Put",
  ratio,
  direction,
});

describe("payoff told in a sentence", () => {
  it("a bought call pays its premium, loses at most that and profits above its breakeven", () => {
    expect(payoffSentenceOf([call(60_000)], 2_000, 2)).toEqual({
      premium: { kind: "pays", amount: 4_000 },
      mostLoss: 4_000,
      profit: { kind: "above", level: 62_000 },
    });
  });

  it("a bought put profits below its breakeven", () => {
    expect(payoffSentenceOf([put(60_000)], 1_500, 1).profit).toEqual({ kind: "below", level: 58_500 });
  });

  it("a sold call receives its premium, has no limit to its loss and profits below its breakeven", () => {
    expect(payoffSentenceOf([call(60_000, "Sell")], -2_000, 1)).toEqual({
      premium: { kind: "receives", amount: 2_000 },
      mostLoss: null,
      profit: { kind: "below", level: 62_000 },
    });
  });

  it("a call spread profits above its breakeven and loses at most its premium", () => {
    const sentence = payoffSentenceOf([call(60_000), call(65_000, "Sell")], 2_000, 1);

    expect(sentence.mostLoss).toBe(2_000);
    expect(sentence.profit).toEqual({ kind: "above", level: 62_000 });
  });

  it("a straddle profits outside its two breakevens, a sold one between them", () => {
    expect(payoffSentenceOf([call(60_000), put(60_000)], 5_000, 1).profit).toEqual({
      kind: "outside",
      low: 55_000,
      high: 65_000,
    });
    expect(payoffSentenceOf([call(60_000, "Sell"), put(60_000, "Sell")], -5_000, 1).profit).toEqual({
      kind: "between",
      low: 55_000,
      high: 65_000,
    });
  });

  it("a package that can only gain, or only lose, says so", () => {
    expect(payoffSentenceOf([call(60_000)], -100, 1).profit).toEqual({ kind: "always" });
    expect(payoffSentenceOf([call(60_000), call(60_000, "Sell")], 100, 1).profit).toEqual({ kind: "never" });
  });
});
