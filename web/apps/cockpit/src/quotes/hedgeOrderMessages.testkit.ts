import type {
  DeskHedgeMessage,
  HedgeOrderMessage,
  HedgeRoutingMessage,
} from "@pricing/desk-kit/wire/deskWire.generated";

export function hedgeOrderOf(overrides: Partial<HedgeOrderMessage> = {}): HedgeOrderMessage {
  return {
    OrderId: "order-1",
    UnderlyingSymbol: "BTC",
    Side: "Sell",
    Units: "2",
    Strategy: "Twap",
    StartsAtUnixMilliseconds: 1_800_000_000_000,
    EndsAtUnixMilliseconds: 1_800_001_800_000,
    LimitPrice: null,
    State: "Working",
    Filled: "0.5",
    AveragePrice: null,
    ArrivalPrice: "50000",
    TimeWeightedPrice: null,
    BenchmarkSource: "OwnSamples",
    SliceCount: 1,
    Refusal: null,
    Actions: ["Pause", "Cancel"],
    ParticipationRate: null,
    ShownSize: null,
    FollowsVolumeProfile: false,
    Fees: "0",
    ...overrides,
  };
}

export function hedgeOf(overrides: Partial<DeskHedgeMessage> = {}): DeskHedgeMessage {
  return {
    HedgeId: "hedge-1",
    UnderlyingSymbol: "BTC",
    Side: "Buy",
    Units: "3",
    Price: "50000",
    Venue: "Bitstamp + Kraken",
    ExecutedAtUnixMilliseconds: 1_800_000_000_000,
    DecidedBy: "alice",
    Fees: "800",
    Shares: [
      { Venue: "Bitstamp", Units: "2", Price: "49990", Fees: "400" },
      { Venue: "Kraken", Units: "1", Price: "50020", Fees: "400" },
    ],
    Routing: null,
    ...overrides,
  };
}

export function routedHedgeOf(
  overrides: Partial<HedgeRoutingMessage> = {},
): DeskHedgeMessage & { Routing: HedgeRoutingMessage } {
  const sentAt = 1_800_000_000_000;
  const order = { Venue: "Kraken", Units: "2", LimitPrice: "50010", SentAtUnixMilliseconds: sentAt, Rejection: null };
  return {
    ...hedgeOf(),
    Routing: {
      UnitsAsked: "4",
      BestVenue: { Venue: "Kraken", Units: "4", Price: "50010", Fees: "480" },
      SavedAgainstBestVenue: "12.5",
      Orders: [
        { ...order, State: "PartiallyFilled", Filled: "1", Price: "49990" },
        { ...order, Venue: "Bybit", State: "Rejected", Filled: "0", Price: "0", Rejection: "halted" },
        {
          ...order,
          Venue: "Bitstamp",
          SentAtUnixMilliseconds: sentAt + 40,
          State: "Filled",
          Filled: "2",
          Price: "50005",
        },
      ],
      ...overrides,
    },
  };
}
