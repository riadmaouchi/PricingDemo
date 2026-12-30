import { applyTraderBoardMessage, type TraderBoard } from "@pricing/desk-kit/chains/traderBoard";
import { traderBoardMessage } from "@pricing/desk-kit/chains/traderBoardMessages.testkit";
import { gainAhead, type PayoffMarket } from "@pricing/desk-kit/quotes/payoffAhead";
import type { TraderBoardMessage } from "@pricing/desk-kit/wire/deskWire.generated";

export const simpleTradeInstant = Date.UTC(2026, 11, 3, 10);

const strikes = [45_000, 50_000, 55_000, 60_000, 65_000, 70_000, 75_000];

const market: PayoffMarket = {
  spot: 60_100,
  forward: 60_200,
  yearsToExpiry: 22 / 365,
  smile: [{ strike: 60_000, volatility: 0.5 }],
};

export function boardOfAnExpectation(message: Partial<TraderBoardMessage> = {}): TraderBoard {
  const offers = (["Call", "Put"] as const).flatMap((right) =>
    strikes.map((strike) =>
      Math.round(
        gainAhead([{ strike, right, ratio: 1, direction: "Buy" }], 0, 1, market, {
          spot: market.spot,
          yearsAhead: 0,
          volatilityShift: 0,
        }),
      ),
    ),
  );
  const application = applyTraderBoardMessage(
    null,
    traderBoardMessage({
      SpotPrice: market.spot,
      Forward: market.forward,
      SpotQuotedAtUnixMilliseconds: simpleTradeInstant - 1_000,
      ValuedAtUnixMilliseconds: simpleTradeInstant - 1_000,
      Composition: {
        OptionIds: [...strikes.map((strike) => `c-${strike}`), ...strikes.map((strike) => `p-${strike}`)],
        IsCall: [...strikes.map(() => true), ...strikes.map(() => false)],
        Strikes: [...strikes, ...strikes],
      },
      values: { BidPrice: offers, AskPrice: offers, ModelVolatility: offers.map(() => 0.5) },
      ...message,
    }),
  );
  if (!("board" in application)) {
    throw new Error("the board was not applied");
  }
  return application.board;
}
