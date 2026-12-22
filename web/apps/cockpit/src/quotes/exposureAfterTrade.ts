import {
  amountOf,
  type ClientSide,
  type DeskQuotingMessage,
  type QuoteStreamMessage,
} from "@pricing/desk-kit/quotes/quoteStreams";
import type { LimitLevel } from "./limitUsage";
import { limitUsageOf } from "./limitUsage";

export type ExposureAfterTrade = {
  side: ClientSide;
  addedDelta: number;
  deltaAfter: number;
  deltaLevel: LimitLevel;
  deltaShare: number;
  addedVega: number;
  vegaAfter: number;
  vegaLevel: LimitLevel;
  vegaShare: number;
};

export function exposuresAfterTradeOf(
  stream: QuoteStreamMessage,
  desk: DeskQuotingMessage,
): ExposureAfterTrade[] | null {
  if (stream.DeskPricing === null) {
    return null;
  }
  const deltaIfBuys = amountOf(stream.DeskPricing.DeskDollarDeltaIfClientBuys);
  const vegaIfBuys = amountOf(stream.DeskPricing.DeskVegaIfClientBuys);
  if (deltaIfBuys === 0 && vegaIfBuys === 0) {
    return null;
  }
  const heldDelta = amountOf(
    desk.Exposure.find((underlying) => underlying.UnderlyingSymbol === stream.UnderlyingSymbol)?.DollarDelta ?? "0",
  );
  const heldVega = amountOf(desk.NetVegaPerVolatilityPoint);
  const deltaLimit = amountOf(desk.MaximumNetDollarDeltaPerUnderlying);
  const vegaLimit = amountOf(desk.MaximumNetVegaPerVolatilityPoint);
  return (["Buy", "Sell"] as const).map((side) => {
    const sign = side === "Buy" ? 1 : -1;
    const addedDelta = sign * deltaIfBuys;
    const addedVega = sign * vegaIfBuys;
    const deltaUsage = limitUsageOf(heldDelta + addedDelta, deltaLimit);
    const vegaUsage = limitUsageOf(heldVega + addedVega, vegaLimit);
    return {
      side,
      addedDelta,
      deltaAfter: heldDelta + addedDelta,
      deltaLevel: deltaUsage.level,
      deltaShare: deltaUsage.share,
      addedVega,
      vegaAfter: heldVega + addedVega,
      vegaLevel: vegaUsage.level,
      vegaShare: vegaUsage.share,
    };
  });
}
