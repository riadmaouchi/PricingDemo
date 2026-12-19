import { describe, expect, it } from "vitest";
import { emptyRow, rowOf, ruleMessageOf, ruleMessagesOf } from "./autoPricingRuleRows";

const rule = {
  UnderlyingSymbol: "BTC",
  MinimumQuantity: "12.5",
  HalfSpreadInTicks: 3,
  SkewInTicks: -1,
  MinimumEdgeInTicks: 2,
  MinimumAbsoluteDelta: 0.4,
  MaximumAbsoluteDelta: null,
};

describe("auto-pricing rule rows", () => {
  it("shows a rule in the trader's notation and reads it back unchanged", () => {
    const row = rowOf(rule, 1, "fr");

    expect(row).toMatchObject({ minimumQuantity: "12,5", minimumAbsoluteDelta: "0,4", maximumAbsoluteDelta: "" });
    expect(ruleMessageOf(row, "fr")).toEqual(rule);
    expect(ruleMessageOf(rowOf(rule, 1, "en"), "en")).toEqual(rule);
  });

  it("reads an empty underlying as every underlying, an empty quantity as zero, in upper case", () => {
    expect(ruleMessageOf({ ...emptyRow(2), underlyingSymbol: " eth ", minimumQuantity: "" }, "en")).toEqual({
      UnderlyingSymbol: "ETH",
      MinimumQuantity: "0",
      HalfSpreadInTicks: 1,
      SkewInTicks: 0,
      MinimumEdgeInTicks: 0,
      MinimumAbsoluteDelta: null,
      MaximumAbsoluteDelta: null,
    });
    expect(ruleMessageOf(emptyRow(3), "fr")?.UnderlyingSymbol).toBeNull();
  });

  it("refuses what it cannot read rather than guessing", () => {
    expect(ruleMessageOf({ ...emptyRow(1), halfSpreadInTicks: "1.5" }, "en")).toBeNull();
    expect(ruleMessageOf({ ...emptyRow(1), skewInTicks: "x" }, "en")).toBeNull();
    expect(ruleMessageOf({ ...emptyRow(1), minimumEdgeInTicks: "" }, "en")).toBeNull();
    expect(ruleMessageOf({ ...emptyRow(1), minimumQuantity: "-3" }, "en")).toBeNull();
    expect(ruleMessageOf({ ...emptyRow(1), minimumAbsoluteDelta: "half" }, "en")).toBeNull();
    expect(ruleMessageOf({ ...emptyRow(1), maximumAbsoluteDelta: "abc" }, "en")).toBeNull();
    expect(ruleMessagesOf([emptyRow(1), { ...emptyRow(2), skewInTicks: "?" }], "en")).toBeNull();
    expect(ruleMessagesOf([emptyRow(1)], "en")).toHaveLength(1);
  });
});
