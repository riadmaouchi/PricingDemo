import type { AutoPricingRuleMessage, AutoPricingRulesMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { localInputOf } from "./hedgeComparisons";
import {
  firstQuotingRulesDraftOf,
  type QuotingRulesComparisonDraft,
  quotingRulesComparisonOf,
  rulesInForceFor,
} from "./quotingRulesComparisons";

const now = Date.UTC(2026, 11, 24, 12, 34);

const ruleOf = (changed: Partial<AutoPricingRuleMessage>): AutoPricingRuleMessage => ({
  UnderlyingSymbol: null,
  MinimumQuantity: "0",
  HalfSpreadInTicks: 3,
  SkewInTicks: 0,
  MinimumEdgeInTicks: 0,
  MinimumAbsoluteDelta: null,
  MaximumAbsoluteDelta: null,
  ClientTier: null,
  MaximumInventorySkewInTicks: 0,
  MaximumVegaSkewInTicks: 0,
  EventWideningInTicks: 0,
  ...changed,
});

const deskWith = (...rules: AutoPricingRuleMessage[]): AutoPricingRulesMessage => ({
  Rules: rules,
  IsFromConfiguration: true,
  ChangedBy: null,
  ChangedAtUnixMilliseconds: null,
  ClientTiers: [{ ClientId: "carol", Tier: "Gold" }],
});

const draft: QuotingRulesComparisonDraft = {
  underlyingSymbol: "BTC",
  startsAt: localInputOf(Date.UTC(2026, 11, 23, 9)),
  durationInHours: "2",
  spreadChanges: ["1", " ", "+2"],
};

const askedOf = (changed: Partial<QuotingRulesComparisonDraft>, desk = deskWith()) =>
  quotingRulesComparisonOf({ ...draft, ...changed }, desk, now);

describe("the pricing rules to compare", () => {
  it("starts from the last whole hours, over since long enough", () => {
    const first = firstQuotingRulesDraftOf("ETH", now);
    expect(Date.parse(first.startsAt)).toBe(Date.UTC(2026, 11, 24, 10));
    expect(first).toMatchObject({ underlyingSymbol: "ETH", durationInHours: "1", spreadChanges: ["1", "2", "3"] });
    expect(quotingRulesComparisonOf(first, deskWith(), now)).toMatchObject({ spreadChanges: [0, 1, 2, 3] });
  });

  it("replays the rules in force first, then the same rules with each change", () => {
    const desk = deskWith(
      ruleOf({ UnderlyingSymbol: "btc", MinimumQuantity: "2.5", SkewInTicks: -1, ClientTier: "Gold" }),
      ruleOf({ UnderlyingSymbol: "ETH", HalfSpreadInTicks: 9 }),
    );
    const asked = askedOf({}, desk);

    expect(asked).toMatchObject({
      spreadChanges: [0, 1, 2],
      request: {
        underlyingSymbol: "BTC",
        from: "2026-12-23T09:00:00.000Z",
        before: "2026-12-23T11:00:00.000Z",
        clientTiers: { carol: "Gold" },
      },
    });
    expect(
      typeof asked === "string"
        ? []
        : asked.request.settings.map(({ rules }) => rules.map((rule) => rule.halfSpreadInTicks)),
    ).toEqual([
      [3, 1],
      [4, 2],
      [5, 3],
    ]);
  });

  it("keeps every condition of a rule and adds the spread the desk quotes when no rule covers a request", () => {
    const rules = rulesInForceFor("BTC", [
      ruleOf({
        MinimumQuantity: "10",
        SkewInTicks: 2,
        MinimumEdgeInTicks: 1,
        MinimumAbsoluteDelta: 0.1,
        MaximumAbsoluteDelta: 0.4,
        ClientTier: "Gold",
        MaximumInventorySkewInTicks: 5,
        MaximumVegaSkewInTicks: 6,
      }),
    ]);

    expect(rules).toEqual([
      {
        underlyingSymbol: null,
        minimumQuantity: 10,
        halfSpreadInTicks: 3,
        skewInTicks: 2,
        minimumEdgeInTicks: 1,
        minimumAbsoluteDelta: 0.1,
        maximumAbsoluteDelta: 0.4,
        clientTier: "Gold",
        maximumInventorySkewInTicks: 5,
        maximumVegaSkewInTicks: 6,
      },
      {
        underlyingSymbol: null,
        minimumQuantity: 0,
        halfSpreadInTicks: 1,
        skewInTicks: 0,
        minimumEdgeInTicks: 0,
        minimumAbsoluteDelta: null,
        maximumAbsoluteDelta: null,
        clientTier: null,
        maximumInventorySkewInTicks: 0,
        maximumVegaSkewInTicks: 0,
      },
    ]);
  });

  it("compares the same change once and the rules in force once", () => {
    expect(askedOf({ spreadChanges: ["0", "1", "+1"] })).toMatchObject({ spreadChanges: [0, 1] });
  });

  it.each([
    ["duration", { durationInHours: "0" }],
    ["duration", { durationInHours: "25" }],
    ["duration", { durationInHours: "1.5" }],
    ["start", { startsAt: "" }],
    ["spreadChange", { spreadChanges: ["1.5"] }],
    ["spreadChange", { spreadChanges: ["1", "-1"] }],
  ] as const)("names the %s that cannot be replayed", (problem, changed) => {
    expect(askedOf(changed)).toBe(problem);
  });

  it("accepts a whole day, over since a minute", () => {
    expect(askedOf({ startsAt: localInputOf(now - 24 * 3_600_000 - 60_000), durationInHours: "24" })).toMatchObject({
      spreadChanges: [0, 1, 2],
    });
    expect(askedOf({ startsAt: localInputOf(now - 24 * 3_600_000), durationInHours: "24" })).toBe("notOver");
  });
});
