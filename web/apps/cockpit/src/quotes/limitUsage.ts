import type { DeskQuotingMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { amountOf } from "@pricing/desk-kit/quotes/quoteStreams";

export type LimitLevel = "comfortable" | "close" | "beyond";

export type LimitUsage = {
  label: string;
  underlyingSymbol: string | null;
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

export function limitUsagesOf(desk: DeskQuotingMessage): LimitUsage[] {
  const deltaLimit = amountOf(desk.MaximumNetDollarDeltaPerUnderlying);
  const vegaLimit = amountOf(desk.MaximumNetVegaPerVolatilityPoint);
  const deltas = desk.Exposure.map((underlying) => {
    const held = amountOf(underlying.DollarDelta);
    return {
      label: "delta",
      underlyingSymbol: underlying.UnderlyingSymbol,
      held,
      limit: deltaLimit,
      ...limitUsageOf(held, deltaLimit),
    };
  }).sort((first, second) => second.share - first.share);
  const vega = amountOf(desk.NetVegaPerVolatilityPoint);
  return [
    ...deltas,
    { label: "netVega", underlyingSymbol: null, held: vega, limit: vegaLimit, ...limitUsageOf(vega, vegaLimit) },
  ];
}

const levelRank: Record<LimitLevel, number> = { comfortable: 0, close: 1, beyond: 2 };

export const limitKeyOf = (usage: LimitUsage) => usage.underlyingSymbol ?? usage.label;

export function limitsRisenOf(previous: ReadonlyMap<string, LimitLevel>, usages: readonly LimitUsage[]): LimitUsage[] {
  return usages.filter((usage) => levelRank[usage.level] > levelRank[previous.get(limitKeyOf(usage)) ?? "comfortable"]);
}
