import { describe, expect, it } from "vitest";
import { emptyRow, rowOf, ruleMessageOf, ruleMessagesOf } from "./autoPricingRuleRows";

const rule = {
  ClientTier: "Gold",
  UnderlyingSymbol: "BTC",
  MinimumQuantity: "12.5",
  HalfSpreadInTicks: 3,
  SkewInTicks: -1,
  MinimumEdgeInTicks: 2,
  MinimumAbsoluteDelta: 0.4,
  MaximumAbsoluteDelta: null,
  MaximumInventorySkewInTicks: 4,
  MaximumVegaSkewInTicks: 2,
  EventWideningInTicks: 5,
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
      ClientTier: null,
      UnderlyingSymbol: "ETH",
      MinimumQuantity: "0",
      HalfSpreadInTicks: 1,
      SkewInTicks: 0,
      MinimumEdgeInTicks: 0,
      MinimumAbsoluteDelta: null,
      MaximumAbsoluteDelta: null,
      MaximumInventorySkewInTicks: 0,
      MaximumVegaSkewInTicks: 0,
      EventWideningInTicks: 0,
    });
    expect(ruleMessageOf(emptyRow(3), "fr")?.UnderlyingSymbol).toBeNull();
    expect(ruleMessageOf({ ...emptyRow(4), clientTier: "  Gold " }, "fr")?.ClientTier).toBe("Gold");
    expect(rowOf({ ...rule, ClientTier: null }, 5, "fr").clientTier).toBe("");
  });

  it("refuses what it cannot read rather than guessing", () => {
    expect(ruleMessageOf({ ...emptyRow(1), halfSpreadInTicks: "1.5" }, "en")).toBeNull();
    expect(ruleMessageOf({ ...emptyRow(1), skewInTicks: "x" }, "en")).toBeNull();
    expect(ruleMessageOf({ ...emptyRow(1), minimumEdgeInTicks: "" }, "en")).toBeNull();
    expect(ruleMessageOf({ ...emptyRow(1), minimumQuantity: "-3" }, "en")).toBeNull();
    expect(ruleMessageOf({ ...emptyRow(1), minimumAbsoluteDelta: "half" }, "en")).toBeNull();
    expect(ruleMessageOf({ ...emptyRow(1), maximumAbsoluteDelta: "abc" }, "en")).toBeNull();
    expect(ruleMessageOf({ ...emptyRow(1), maximumInventorySkewInTicks: "-1" }, "en")).toBeNull();
    expect(ruleMessageOf({ ...emptyRow(1), maximumInventorySkewInTicks: "21" }, "en")).toBeNull();
    expect(ruleMessageOf({ ...emptyRow(1), maximumVegaSkewInTicks: "-1" }, "en")).toBeNull();
    expect(ruleMessageOf({ ...emptyRow(1), maximumVegaSkewInTicks: "21" }, "en")).toBeNull();
    expect(ruleMessageOf({ ...emptyRow(1), maximumVegaSkewInTicks: "a" }, "en")).toBeNull();
    expect(ruleMessageOf({ ...emptyRow(1), maximumVegaSkewInTicks: "20" }, "en")?.MaximumVegaSkewInTicks).toBe(20);
    for (const refused of ["-1", "51", "a"]) {
      expect(ruleMessageOf({ ...emptyRow(1), eventWideningInTicks: refused }, "en")).toBeNull();
    }
    expect(ruleMessageOf({ ...emptyRow(1), eventWideningInTicks: "50" }, "en")?.EventWideningInTicks).toBe(50);
    expect(
      ruleMessageOf({ ...emptyRow(1), maximumInventorySkewInTicks: "20" }, "en")?.MaximumInventorySkewInTicks,
    ).toBe(20);
    expect(ruleMessagesOf([emptyRow(1), { ...emptyRow(2), skewInTicks: "?" }], "en")).toBeNull();
    expect(ruleMessagesOf([emptyRow(1)], "en")).toHaveLength(1);
  });
});
