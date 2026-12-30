import {
  amountOf,
  type ClientSide,
  type DeskQuotingMessage,
  type QuoteStreamMessage,
} from "@pricing/desk-kit/quotes/quoteStreams";
import type { TradeRiskMessage } from "@pricing/desk-kit/wire/deskWire.generated";
import { type LimitLevel, limitUsageOf } from "./limitUsage";

export const clientSides = ["Buy", "Sell"] as const satisfies readonly ClientSide[];

export type BookChange = "reduces" | "increases" | "mixed" | "unchanged";

export type RiskMeasure = "delta" | "vega" | "hedgedMove" | "worstLoss";

export type AmountAgainstItsLimit = { amount: number; share: number; level: LimitLevel };

export type RiskLine = {
  measure: RiskMeasure;
  now: AmountAgainstItsLimit | null;
  after: Record<ClientSide, AmountAgainstItsLimit | null>;
};

export type ExposureAfterTrade = {
  lines: RiskLine[];
  change: Record<ClientSide, BookChange> | null;
  refusal: Record<ClientSide, string | null>;
  isEstimated: boolean;
};

const smallestShareThatCounts = 0.001;

const against = (amount: number, limit: number): AmountAgainstItsLimit => ({ amount, ...limitUsageOf(amount, limit) });

const withoutLimit = (amount: number): AmountAgainstItsLimit => ({ amount, share: 0, level: "comfortable" });

function changeOf(lines: readonly RiskLine[], side: ClientSide): BookChange {
  const moves = lines
    .map(({ now, after }) => (after[side]?.share ?? 0) - (now?.share ?? 0))
    .filter((move) => Math.abs(move) >= smallestShareThatCounts);
  if (moves.length === 0) {
    return "unchanged";
  }
  if (moves.every((move) => move > 0)) {
    return "increases";
  }
  return moves.every((move) => move < 0) ? "reduces" : "mixed";
}

function measuredByTheEngine(risk: TradeRiskMessage | null, maximumStressLoss: number): RiskLine[] {
  if (risk === null) {
    return (["hedgedMove", "worstLoss"] as const).map((measure) => ({
      measure,
      now: null,
      after: { Buy: null, Sell: null },
    }));
  }
  const { IfClientBuys: buys, IfClientSells: sells } = risk;
  return [
    {
      measure: "hedgedMove",
      now: withoutLimit(buys.Before.ResultOfAMoveOnceHedged),
      after: {
        Buy: withoutLimit(buys.After.ResultOfAMoveOnceHedged),
        Sell: withoutLimit(sells.After.ResultOfAMoveOnceHedged),
      },
    },
    {
      measure: "worstLoss",
      now: against(buys.Before.WorstLoss, maximumStressLoss),
      after: {
        Buy: against(buys.After.WorstLoss, maximumStressLoss),
        Sell: against(sells.After.WorstLoss, maximumStressLoss),
      },
    },
  ];
}

export function exposureAfterTradeOf(
  stream: QuoteStreamMessage,
  desk: DeskQuotingMessage,
  risk: TradeRiskMessage | null,
): ExposureAfterTrade | null {
  if (stream.DeskPricing === null) {
    return null;
  }
  const deltaIfBuys = amountOf(stream.DeskPricing.DeskDollarDeltaIfClientBuys);
  const vegaIfBuys = amountOf(stream.DeskPricing.DeskVegaIfClientBuys);
  if (deltaIfBuys === 0 && vegaIfBuys === 0) {
    return null;
  }
  const lineOf = (measure: RiskMeasure, held: number, addedIfBuys: number, limit: number): RiskLine => ({
    measure,
    now: against(held, limit),
    after: { Buy: against(held + addedIfBuys, limit), Sell: against(held - addedIfBuys, limit) },
  });
  const heldDelta = amountOf(
    desk.Exposure.find((underlying) => underlying.UnderlyingSymbol === stream.UnderlyingSymbol)?.DollarDelta ?? "0",
  );
  const lines = [
    lineOf("delta", heldDelta, deltaIfBuys, amountOf(desk.MaximumNetDollarDeltaPerUnderlying)),
    lineOf(
      "vega",
      amountOf(desk.NetVegaPerVolatilityPoint),
      vegaIfBuys,
      amountOf(desk.MaximumNetVegaPerVolatilityPoint),
    ),
    ...measuredByTheEngine(risk, amountOf(desk.MaximumStressLoss)),
  ];
  return {
    lines,
    change: risk === null ? null : { Buy: changeOf(lines, "Buy"), Sell: changeOf(lines, "Sell") },
    refusal: { Buy: risk?.IfClientBuys.Refusal ?? null, Sell: risk?.IfClientSells.Refusal ?? null },
    isEstimated: risk !== null && (risk.IfClientBuys.IsEstimated || risk.IfClientSells.IsEstimated),
  };
}
