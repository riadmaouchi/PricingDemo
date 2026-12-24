import type { ParentOrderMessage } from "@pricing/desk-kit/wire/deskWire.generated";

export function deskParentOrderOf(overrides: Partial<ParentOrderMessage> = {}): ParentOrderMessage {
  return {
    OrderId: "order-1",
    ClientId: "client-1",
    ClientName: "Acme Fund",
    OptionId: "call-1",
    UnderlyingSymbol: "BTC",
    ExpiryDate: "2026-12-25",
    Strike: "60000",
    Right: "Call",
    Side: "Buy",
    Quantity: "20",
    StartsAtUnixMilliseconds: 1_800_000_000_000,
    EndsAtUnixMilliseconds: 1_800_003_600_000,
    LimitPrice: null,
    State: "Working",
    QuantityDone: "5",
    AveragePrice: null,
    OpenChildRequest: null,
    Trades: [],
    Refusal: null,
    Actions: ["Pause", "Stop"],
    ...overrides,
  };
}
