import type { QuoteStreamMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { quoteStream } from "@pricing/desk-kit/quotes/quoteStreams.testkit";

export function pricedInVolatility(overrides: Partial<QuoteStreamMessage> = {}): QuoteStreamMessage {
  return quoteStream({
    TheoreticalValue: 3393.977900405363,
    Bid: "3380",
    Ask: "3410",
    ScreenBid: "3370",
    ScreenAsk: "3430",
    DeskPricing: {
      VolatilityShift: 0,
      DeskDollarDeltaIfClientBuys: "0",
      DeskVegaIfClientBuys: "0",
      PricedWith: [
        {
          OptionId: "option-1",
          TheoreticalValue: 3393.977900405363,
          ModelVolatility: 0.5,
          Vega: 6776.340547979036,
          Forward: 60_000,
          SpotPrice: 60_000,
          ParametersVersion: 1,
          VolatilitySource: "Smile",
          CarrySource: "PutCallParity",
          MarketTheoreticalValue: 3393.977900405363,
          DeskMarksVersion: 0,
          ScreenBid: "3370",
          ScreenAsk: "3430",
        },
      ],
    },
    ...overrides,
  });
}

type PackageLeg = { optionId: string; direction: "Buy" | "Sell"; ratio?: number; expiryDate?: string | null };

export function packagePricedInVolatility(
  legs: readonly PackageLeg[],
  overrides: Partial<QuoteStreamMessage> = {},
): QuoteStreamMessage {
  const priced = pricedInVolatility().DeskPricing;
  const trace = priced?.PricedWith[0];
  if (!priced || !trace) {
    throw new Error("the request is not priced");
  }
  return pricedInVolatility({
    TickSize: "5",
    StrategyName: "Package",
    TheoreticalValue: 0,
    Bid: "-10",
    Ask: "10",
    Legs: legs.map(({ optionId, direction, ratio = 1, expiryDate = null }) => ({
      OptionId: optionId,
      Strike: "60000",
      Right: "Call",
      Ratio: ratio,
      Direction: direction,
      ExpiryDate: expiryDate,
    })),
    DeskPricing: { ...priced, PricedWith: legs.map(({ optionId }) => ({ ...trace, OptionId: optionId })) },
    ...overrides,
  });
}
