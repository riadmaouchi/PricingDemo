import { isPositive } from "./positiveNumber";
import { marketMidOf, type OptionSideValues, type StrikeRow } from "./strikeRows";

export type MarketPosition = {
  versusMidInDollars: number;
  versusMidInTicks: number;
  placeInSpread: number;
  volatilityPointsAboveMarket: number;
};

function pricedVolatilityOf(
  values: { DeskVolatility: number; ModelVolatility: number },
  modelVolatility: number,
): number {
  if (values.DeskVolatility > 0) {
    return values.DeskVolatility;
  }
  return values.ModelVolatility > 0 ? values.ModelVolatility : modelVolatility;
}

export function fairValueOf(values: OptionSideValues): number {
  return values.DeskFairValue > 0 ? values.DeskFairValue : values.TheoreticalValue;
}

export function marketPositionOf(values: OptionSideValues | null, modelVolatility: number): MarketPosition | null {
  if (!values) {
    return null;
  }
  const mid = marketMidOf(values);
  const fair = fairValueOf(values);
  const versusMidInDollars = fair - mid;
  const spread = values.AskPrice - values.BidPrice;
  return {
    versusMidInDollars,
    versusMidInTicks: values.TickSize > 0 ? versusMidInDollars / values.TickSize : Number.NaN,
    placeInSpread: spread > 0 ? (fair - values.BidPrice) / spread : Number.NaN,
    volatilityPointsAboveMarket: (pricedVolatilityOf(values, modelVolatility) - values.MidImpliedVolatility) * 100,
  };
}

export type TradeSignal = {
  action: "buy" | "sell";
  price: number;
  amount: number;
  edgeInTicks: number;
  edgeInDollars: number;
};

export const signalThresholdsInTicks = [0, 1, 2, 3, 5, 10] as const;
export const defaultSignalThresholdInTicks = 2;

export function bestEdgeOf(values: OptionSideValues | null, isMarketReliable = true): TradeSignal | null {
  if (!values || !isMarketReliable || !isPositive(fairValueOf(values)) || !isPositive(values.TickSize)) {
    return null;
  }
  const fair = fairValueOf(values);
  const isCrossed = values.BidPrice > 0 && values.AskPrice > 0 && values.BidPrice >= values.AskPrice;
  if (isCrossed) {
    return null;
  }
  const buy: TradeSignal | null =
    values.AskPrice > 0
      ? {
          action: "buy",
          price: values.AskPrice,
          amount: values.AskAmount,
          edgeInDollars: fair - values.AskPrice,
          edgeInTicks: (fair - values.AskPrice) / values.TickSize,
        }
      : null;
  const sell: TradeSignal | null =
    values.BidPrice > 0
      ? {
          action: "sell",
          price: values.BidPrice,
          amount: values.BidAmount,
          edgeInDollars: values.BidPrice - fair,
          edgeInTicks: (values.BidPrice - fair) / values.TickSize,
        }
      : null;
  if (!buy || !sell) {
    return buy ?? sell;
  }
  return buy.edgeInDollars >= sell.edgeInDollars ? buy : sell;
}

export function isSignal(edge: TradeSignal | null, thresholdInTicks: number): boolean {
  return edge !== null && edge.edgeInDollars > 0 && edge.edgeInTicks >= thresholdInTicks;
}

export function tradeSignalOf(
  values: OptionSideValues | null,
  thresholdInTicks: number,
  isMarketReliable = true,
): TradeSignal | null {
  const edge = bestEdgeOf(values, isMarketReliable);
  return edge && isSignal(edge, thresholdInTicks) ? edge : null;
}

export type ChainOpportunity = { strike: number; side: "call" | "put"; edge: TradeSignal };

export function isOutOfTheMoney(strike: number, side: "call" | "put", forward: number): boolean {
  if (!isPositive(forward)) {
    return true;
  }
  return side === "call" ? strike >= forward : strike < forward;
}

export function opportunitiesOf(
  rows: StrikeRow[],
  isMarketReliable: boolean,
  count: number,
  forward = Number.NaN,
): ChainOpportunity[] {
  return rows
    .flatMap((row) =>
      (["call", "put"] as const)
        .filter((side) => isOutOfTheMoney(row.strike, side, forward))
        .map((side) => ({ strike: row.strike, side, edge: bestEdgeOf(row[side], isMarketReliable) })),
    )
    .filter((opportunity): opportunity is ChainOpportunity => opportunity.edge !== null)
    .sort((left, right) => right.edge.edgeInTicks - left.edge.edgeInTicks)
    .slice(0, count);
}

export type SmilePoint = {
  strike: number;
  model: number;
  bid: number;
  mid: number;
  ask: number;
  mark: number;
};

export function smileOf(rows: StrikeRow[], spotPrice: number): SmilePoint[] {
  return rows
    .map((row) => {
      const outOfTheMoney = row.strike < spotPrice ? row.put : row.call;
      const side = outOfTheMoney ?? row.call ?? row.put;
      return side
        ? {
            strike: row.strike,
            model: side.ModelVolatility,
            bid: side.BidImpliedVolatility,
            mid: side.MidImpliedVolatility,
            ask: side.AskImpliedVolatility,
            mark: side.MarkImpliedVolatility,
          }
        : null;
    })
    .filter(
      (point): point is SmilePoint =>
        point !== null && [point.bid, point.mid, point.ask, point.mark].some(Number.isFinite),
    );
}
