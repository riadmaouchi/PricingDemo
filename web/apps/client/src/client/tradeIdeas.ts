import { unitsOf } from "@pricing/desk-kit/chains/contractUnits";
import { hasTradingHours } from "@pricing/desk-kit/chains/expiryCalendar";
import { quoteRequestOf } from "@pricing/desk-kit/chains/quoteRequests";
import type { StrikeRow } from "@pricing/desk-kit/chains/strikeRows";
import type { TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { indicativePremiumOf } from "@pricing/desk-kit/quotes/indicativePremium";
import { payoffAtExpiry, payoffSummaryOf } from "@pricing/desk-kit/quotes/payoff";
import { chanceOfGain, type PayoffMarket } from "@pricing/desk-kit/quotes/payoffAhead";
import type { QuotedOptionRequest } from "@pricing/desk-kit/quotes/quoteStreams";
import type { StrategyKind, StrategyLegRequest } from "@pricing/desk-kit/quotes/strategies";

export const marketViews = ["up", "down", "move"] as const;

export type MarketView = (typeof marketViews)[number];

export type IdeaName = "call" | "callSpread" | "farCall" | "put" | "putSpread" | "farPut" | "straddle" | "strangle";

export type TradeIdea = {
  name: IdeaName;
  kind: StrategyKind;
  legs: StrategyLegRequest[];
  premium: number;
  contracts: number;
  units: number;
  cost: number;
  gainAtTheTarget: number;
  breakevens: readonly number[];
  chance: number;
  smallestBudget: number;
};

type Expectation = {
  board: TraderBoard;
  rows: readonly StrikeRow[];
  market: PayoffMarket;
  view: MarketView;
  target: number;
  budget: number;
};

type Drafted = { name: IdeaName; kind: StrategyKind; legs: (StrategyLegRequest | null)[] };

const smallestShareOfAContract = 0.01;

export function contractsWithin(budget: number, costOfOne: number, underlyingSymbol: string): number {
  const affordable = budget / costOfOne;
  const smallest = hasTradingHours(underlyingSymbol) ? 1 : smallestShareOfAContract;
  if (!Number.isFinite(affordable) || affordable < smallest) {
    return 0;
  }
  const step = Math.max(smallest, 10 ** (Math.floor(Math.log10(affordable)) - 1));
  return Number((Math.floor(affordable / step + 1e-9) * step).toPrecision(6));
}

export function targetsOf(view: MarketView, target: number, spot: number): readonly number[] {
  return view === "move" ? [target, Math.max(0, 2 * spot - target)] : [target];
}

function draftedFor({ rows, market, view, target }: Expectation): Drafted[] {
  const nearest = (level: number, isOffered: (strike: number) => boolean = () => true) =>
    rows
      .filter((row) => isOffered(row.strike))
      .reduce<StrikeRow | undefined>(
        (best, row) =>
          best === undefined || Math.abs(row.strike - level) < Math.abs(best.strike - level) ? row : best,
        undefined,
      );
  const legOn = (
    row: StrikeRow | undefined,
    right: "Call" | "Put",
    direction: "Buy" | "Sell" = "Buy",
  ): StrategyLegRequest | null => {
    const optionId = right === "Call" ? row?.callOptionId : row?.putOptionId;
    return row && optionId ? { optionId, strike: row.strike, right, ratio: 1, direction } : null;
  };
  const middle = nearest(market.forward);
  const center = middle?.strike ?? market.forward;
  const above = (strike: number) => strike > center;
  const below = (strike: number) => strike < center;
  const distance = Math.abs(target - market.spot);
  switch (view) {
    case "up":
      return [
        { name: "call", kind: "Option", legs: [legOn(middle, "Call")] },
        {
          name: "callSpread",
          kind: "CallSpread",
          legs: [legOn(middle, "Call"), legOn(nearest(target, above), "Call", "Sell")],
        },
        { name: "farCall", kind: "Option", legs: [legOn(nearest(market.spot + distance / 2, above), "Call")] },
      ];
    case "down":
      return [
        { name: "put", kind: "Option", legs: [legOn(middle, "Put")] },
        {
          name: "putSpread",
          kind: "PutSpread",
          legs: [legOn(middle, "Put"), legOn(nearest(target, below), "Put", "Sell")],
        },
        { name: "farPut", kind: "Option", legs: [legOn(nearest(market.spot - distance / 2, below), "Put")] },
      ];
    case "move":
      return [
        { name: "straddle", kind: "Straddle", legs: [legOn(middle, "Call"), legOn(middle, "Put")] },
        {
          name: "strangle",
          kind: "Strangle",
          legs: [
            legOn(nearest(market.spot - distance / 2, below), "Put"),
            legOn(nearest(market.spot + distance / 2, above), "Call"),
          ],
        },
      ];
  }
}

export function tradeIdeasOf(expectation: Expectation): TradeIdea[] {
  const { board, market, view, target, budget } = expectation;
  const symbol = board.UnderlyingSymbol;
  return draftedFor(expectation).flatMap(({ name, kind, legs: drafted }) => {
    const legs = drafted.filter((leg) => leg !== null);
    const premium = legs.length === drafted.length ? indicativePremiumOf(legs, board) : null;
    if (premium === null || premium <= 0) {
      return [];
    }
    const costOfOne = premium * unitsOf(symbol, 1);
    const contracts = contractsWithin(budget, costOfOne, symbol);
    const units = unitsOf(symbol, contracts);
    const { breakevens } = payoffSummaryOf(legs, premium, 1);
    return [
      {
        name,
        kind,
        legs,
        premium,
        contracts,
        units,
        cost: premium * units,
        gainAtTheTarget: Math.min(
          ...targetsOf(view, target, market.spot).map((price) => payoffAtExpiry(legs, premium, units, price)),
        ),
        breakevens,
        chance: chanceOfGain(legs, premium, breakevens, market),
        smallestBudget: costOfOne * (hasTradingHours(symbol) ? 1 : smallestShareOfAContract),
      },
    ];
  });
}

export function requestOf(idea: TradeIdea, board: TraderBoard, rows: readonly StrikeRow[]): QuotedOptionRequest | null {
  const [first] = idea.legs;
  if (!first) {
    return null;
  }
  const option = quoteRequestOf(board, rows, first.strike, first.right === "Call" ? "call" : "put");
  return (
    option && {
      ...option,
      side: "Buy",
      asked: { side: "Buy", contracts: idea.contracts },
      ...(idea.kind === "Option" ? {} : { strategy: { kind: idea.kind, legs: idea.legs } }),
    }
  );
}
