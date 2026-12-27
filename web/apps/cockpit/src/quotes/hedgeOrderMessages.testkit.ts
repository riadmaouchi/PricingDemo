import type { HedgeOrderMessage } from "@pricing/desk-kit/wire/deskWire.generated";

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
    ...overrides,
  };
}
