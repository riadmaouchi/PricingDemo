import type { QuoteStreamMessage } from "./quoteStreams";

export function quoteStream(overrides: Partial<QuoteStreamMessage> = {}): QuoteStreamMessage {
  return {
    RequestId: "request-1",
    ClientId: "trader-1",
    OptionId: "option-1",
    UnderlyingSymbol: "BTC",
    ExpiryDate: "2026-12-25",
    Strike: "60000",
    Right: "Call",
    Quantity: "10",
    Status: "Streaming",
    Mode: "Automatic",
    HalfSpreadInTicks: 2,
    SkewInTicks: 0,
    Bid: "3590",
    Ask: "3615",
    QuoteVersion: 1,
    ValidUntilUnixMilliseconds: Date.now() + 2_000,
    TheoreticalValue: 3601.3,
    TickSize: "5",
    ExpiresAtUnixMilliseconds: Date.now() + 120_000,
    TradeSide: null,
    TradePrice: null,
    SizeTicksOnBid: 0,
    SizeTicksOnAsk: 0,
    ScreenBid: "3600",
    ScreenAsk: "3620",
    RejectionReason: null,
    Decisions: [
      {
        AtUnixMilliseconds: 1_800_000_000_000,
        DecidedBy: "trader-1",
        Kind: "Requested",
        Detail: "BTC 2026-12-25 60000 Call x 10",
      },
    ],
    StrategyName: "Option",
    Legs: [{ OptionId: "option-1", Strike: "60000", Right: "Call", Ratio: 1, Direction: "Buy", ExpiryDate: null }],
    DeskPricing: null,
    ...overrides,
  };
}
