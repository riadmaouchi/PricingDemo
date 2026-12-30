import { measureOf, type TraderBoard } from "../chains/traderBoard";
import type { PayoffLeg } from "./payoff";
import type { ClientSide } from "./quoteStreams";

export function takenFrom(side: ClientSide, legs: readonly PayoffLeg[]): readonly PayoffLeg[] {
  return side === "Buy"
    ? legs
    : legs.map((leg) => ({ ...leg, direction: leg.direction === "Buy" ? ("Sell" as const) : ("Buy" as const) }));
}

export function indicativePremiumOf(legs: readonly PayoffLeg[], board: TraderBoard): number | null {
  const [bids, asks, values] = [
    measureOf(board, "BidPrice"),
    measureOf(board, "AskPrice"),
    measureOf(board, "TheoreticalValue"),
  ];
  let premium = 0;
  for (const leg of legs) {
    const index = board.Composition.Strikes.findIndex(
      (strike, position) => strike === leg.strike && board.Composition.IsCall[position] === (leg.right === "Call"),
    );
    const price = [(leg.direction === "Buy" ? asks : bids)[index], values[index]].find(
      (candidate) => candidate !== undefined && candidate > 0,
    );
    if (price === undefined) {
      return null;
    }
    premium += (leg.direction === "Buy" ? 1 : -1) * leg.ratio * price;
  }
  return premium;
}
