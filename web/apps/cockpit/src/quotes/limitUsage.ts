import { describeExpiry } from "@pricing/desk-kit/chains/expiryCalendar";
import type { DeskQuotingMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { amountOf } from "@pricing/desk-kit/quotes/quoteStreams";

export type LimitLevel = "comfortable" | "close" | "beyond";

export type LimitUsage = {
  label: "delta" | "netVega" | "expiryVega" | "nearExpiry" | "stressLoss";
  underlyingSymbol: string | null;
  expiryDate?: string;
  held: number;
  limit: number;
  share: number;
  level: LimitLevel;
};

const closeShare = 0.8;

function levelOf(share: number): LimitLevel {
  if (share >= 1) {
    return "beyond";
  }
  return share >= closeShare ? "close" : "comfortable";
}

export function limitUsageOf(held: number, limit: number): Pick<LimitUsage, "share" | "level"> {
  const share = limit > 0 ? Math.abs(held) / limit : 0;
  return { share, level: levelOf(share) };
}

function usageOfExpiry(
  label: "expiryVega" | "nearExpiry",
  expiry: { UnderlyingSymbol: string; ExpiryDate: string },
  heldOnTheWire: string,
  limitOnTheWire: string,
): LimitUsage {
  const [held, limit] = [amountOf(heldOnTheWire), amountOf(limitOnTheWire)];
  return {
    label,
    underlyingSymbol: expiry.UnderlyingSymbol,
    expiryDate: expiry.ExpiryDate,
    held,
    limit,
    ...limitUsageOf(held, limit),
  };
}

export function limitUsagesOf(desk: DeskQuotingMessage): LimitUsage[] {
  const deltaLimit = amountOf(desk.MaximumNetDollarDeltaPerUnderlying);
  const vegaLimit = amountOf(desk.MaximumNetVegaPerVolatilityPoint);
  const deltas = desk.Exposure.map((underlying) => {
    const held = amountOf(underlying.DollarDelta);
    return {
      label: "delta" as const,
      underlyingSymbol: underlying.UnderlyingSymbol,
      held,
      limit: deltaLimit,
      ...limitUsageOf(held, deltaLimit),
    };
  }).sort((first, second) => second.share - first.share);
  const vega = amountOf(desk.NetVegaPerVolatilityPoint);
  const stressLoss = amountOf(desk.WorstStressLoss);
  const stressLossLimit = amountOf(desk.MaximumStressLoss);
  const fullestExpiry = desk.LargestExpiryVega;
  const nearExpiry = desk.LargestNearExpiryLoss;
  return [
    ...deltas,
    { label: "netVega", underlyingSymbol: null, held: vega, limit: vegaLimit, ...limitUsageOf(vega, vegaLimit) },
    ...(fullestExpiry === null
      ? []
      : [
          usageOfExpiry(
            "expiryVega",
            fullestExpiry,
            fullestExpiry.VegaPerVolatilityPoint,
            desk.MaximumNetVegaPerExpiry,
          ),
        ]),
    ...(nearExpiry === null
      ? []
      : [usageOfExpiry("nearExpiry", nearExpiry, nearExpiry.Loss, desk.NearExpiryLossToWarnAt)]),
    {
      label: "stressLoss",
      underlyingSymbol: null,
      held: stressLoss,
      limit: stressLossLimit,
      ...limitUsageOf(stressLoss, stressLossLimit),
    },
  ];
}

const levelRank: Record<LimitLevel, number> = { comfortable: 0, close: 1, beyond: 2 };

export const limitKeyOf = (usage: LimitUsage) =>
  usage.label === "delta" ? (usage.underlyingSymbol ?? usage.label) : usage.label;

export function limitsRisenOf(previous: ReadonlyMap<string, LimitLevel>, usages: readonly LimitUsage[]): LimitUsage[] {
  return usages.filter((usage) => levelRank[usage.level] > levelRank[previous.get(limitKeyOf(usage)) ?? "comfortable"]);
}

export function limitNamesOf(usage: LimitUsage, expiryFormat: Intl.DateTimeFormat) {
  return {
    underlying: usage.underlyingSymbol,
    expiry: usage.expiryDate === undefined ? "" : describeExpiry(usage.expiryDate, expiryFormat),
  };
}
