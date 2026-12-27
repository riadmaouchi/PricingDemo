import { submitToGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import type { AutoPricingRuleMessage, AutoPricingRulesMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { localInputOf } from "./hedgeComparisons";

export type ComparedQuotingRules = {
  trades: number;
  hitRatio: number | null;
  refusedHits: number;
  partialFills: number;
  edgeInDollars: number;
  markOuts: { horizonInMilliseconds: number; dollars: number }[];
  peakDollarDelta: number;
  peakVegaPerVolatilityPoint: number;
  riskRefusals: Record<string, number>;
};

export type QuotingRulesComparison = {
  underlyingSymbol: string;
  recordedRequests: number;
  withoutATrade: number;
  withoutAMarket: number;
  replayedRequests: number;
  settings: ComparedQuotingRules[];
};

export type ComparedQuotingRule = {
  underlyingSymbol: string | null;
  minimumQuantity: number;
  halfSpreadInTicks: number;
  skewInTicks: number;
  minimumEdgeInTicks: number;
  minimumAbsoluteDelta: number | null;
  maximumAbsoluteDelta: number | null;
  clientTier: string | null;
  maximumInventorySkewInTicks: number;
  maximumVegaSkewInTicks: number;
};

export type QuotingRulesComparisonRequest = {
  underlyingSymbol: string;
  from: string;
  before: string;
  clientTiers: Record<string, string>;
  settings: { rules: ComparedQuotingRule[] }[];
};

export type QuotingRulesComparisonDraft = {
  underlyingSymbol: string;
  startsAt: string;
  durationInHours: string;
  spreadChanges: readonly string[];
};

export type QuotingRulesDraftProblem = "duration" | "start" | "notOver" | "spreadChange";

export type AskedQuotingRulesComparison = { spreadChanges: number[]; request: QuotingRulesComparisonRequest };

export const quotingRulesComparisonsPath = "/api/backtests/quoting-rules-comparisons";

export const halfSpreadWithoutARuleInTicks = 1;

const minuteInMilliseconds = 60_000;
const hourInMilliseconds = 60 * minuteInMilliseconds;
const longestPeriodInHours = 24;
const narrowestHalfSpreadInTicks = 1;

const ruleOfEveryRequest: ComparedQuotingRule = {
  underlyingSymbol: null,
  minimumQuantity: 0,
  halfSpreadInTicks: halfSpreadWithoutARuleInTicks,
  skewInTicks: 0,
  minimumEdgeInTicks: 0,
  minimumAbsoluteDelta: null,
  maximumAbsoluteDelta: null,
  clientTier: null,
  maximumInventorySkewInTicks: 0,
  maximumVegaSkewInTicks: 0,
};

const comparedRuleOf = (rule: AutoPricingRuleMessage): ComparedQuotingRule => ({
  underlyingSymbol: rule.UnderlyingSymbol,
  minimumQuantity: Number(rule.MinimumQuantity),
  halfSpreadInTicks: rule.HalfSpreadInTicks,
  skewInTicks: rule.SkewInTicks,
  minimumEdgeInTicks: rule.MinimumEdgeInTicks,
  minimumAbsoluteDelta: rule.MinimumAbsoluteDelta,
  maximumAbsoluteDelta: rule.MaximumAbsoluteDelta,
  clientTier: rule.ClientTier,
  maximumInventorySkewInTicks: rule.MaximumInventorySkewInTicks,
  maximumVegaSkewInTicks: rule.MaximumVegaSkewInTicks,
});

export function rulesInForceFor(
  underlyingSymbol: string,
  rules: readonly AutoPricingRuleMessage[],
): ComparedQuotingRule[] {
  const ofTheUnderlying = rules.filter(
    (rule) => rule.UnderlyingSymbol === null || rule.UnderlyingSymbol.toUpperCase() === underlyingSymbol.toUpperCase(),
  );
  return [...ofTheUnderlying.map(comparedRuleOf), ruleOfEveryRequest];
}

export function firstQuotingRulesDraftOf(underlyingSymbol: string, now: number): QuotingRulesComparisonDraft {
  const lastWholeHour = Math.floor(now / hourInMilliseconds) * hourInMilliseconds;
  return {
    underlyingSymbol,
    startsAt: localInputOf(lastWholeHour - 2 * hourInMilliseconds),
    durationInHours: "1",
    spreadChanges: ["1", "2", "3"],
  };
}

function wholeNumberOf(typed: string): number | null {
  const trimmed = typed.trim();
  return /^[+-]?\d+$/.test(trimmed) ? Number(trimmed) : null;
}

export function settingsUnderSpreadChanges(
  underlyingSymbol: string,
  rulesOfTheDesk: readonly AutoPricingRuleMessage[],
  typedChanges: readonly string[],
): { spreadChanges: number[]; settings: { rules: ComparedQuotingRule[] }[] } | null {
  const rules = rulesInForceFor(underlyingSymbol, rulesOfTheDesk);
  const changes = typedChanges.filter((typed) => typed.trim() !== "").map(wholeNumberOf);
  const narrowest = Math.min(...rules.map((rule) => rule.halfSpreadInTicks));
  const readable = changes.filter(
    (change) => change !== null && narrowest + change >= narrowestHalfSpreadInTicks,
  ) as number[];
  if (readable.length < changes.length) {
    return null;
  }
  const spreadChanges = [...new Set([0, ...readable])];
  return {
    spreadChanges,
    settings: spreadChanges.map((change) => ({
      rules: rules.map((rule) => ({ ...rule, halfSpreadInTicks: rule.halfSpreadInTicks + change })),
    })),
  };
}

export function quotingRulesComparisonOf(
  draft: QuotingRulesComparisonDraft,
  desk: AutoPricingRulesMessage,
  now: number,
): AskedQuotingRulesComparison | QuotingRulesDraftProblem {
  const hours = wholeNumberOf(draft.durationInHours);
  if (hours === null || hours < 1 || hours > longestPeriodInHours) {
    return "duration";
  }
  const from = Date.parse(draft.startsAt);
  if (Number.isNaN(from)) {
    return "start";
  }
  const before = from + hours * hourInMilliseconds;
  if (before > now - minuteInMilliseconds) {
    return "notOver";
  }
  const asked = settingsUnderSpreadChanges(draft.underlyingSymbol, desk.Rules, draft.spreadChanges);
  if (asked === null) {
    return "spreadChange";
  }
  return {
    spreadChanges: asked.spreadChanges,
    request: {
      underlyingSymbol: draft.underlyingSymbol,
      from: new Date(from).toISOString(),
      before: new Date(before).toISOString(),
      clientTiers: Object.fromEntries(desk.ClientTiers.map((line) => [line.ClientId, line.Tier])),
      settings: asked.settings,
    },
  };
}

export function compareQuotingRules({ request }: AskedQuotingRulesComparison): Promise<QuotingRulesComparison> {
  return submitToGateway<QuotingRulesComparison>(quotingRulesComparisonsPath, request);
}
