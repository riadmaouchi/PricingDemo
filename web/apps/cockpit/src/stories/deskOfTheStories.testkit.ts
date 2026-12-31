import type { DeskQuotingMessage } from "@pricing/desk-kit/quotes/quoteStreams";

export const deskWithinItsLimits: DeskQuotingMessage = {
  IsHalted: false,
  HaltedAtUnixMilliseconds: null,
  HaltedBy: null,
  Reason: null,
  Exposure: [
    { UnderlyingSymbol: "BTC", DollarDelta: "1200000", VegaPerVolatilityPoint: "900" },
    { UnderlyingSymbol: "ETH", DollarDelta: "-300000", VegaPerVolatilityPoint: "-200" },
  ],
  NetVegaPerVolatilityPoint: "42000",
  MaximumNetDollarDeltaPerUnderlying: "5000000",
  MaximumNetVegaPerVolatilityPoint: "250000",
  WorstStressLoss: "900000",
  MaximumStressLoss: "5000000",
  LargestExpiryVega: null,
  MaximumNetVegaPerExpiry: "150000",
  LargestNearExpiryLoss: null,
  NearExpiryLossToWarnAt: "100000",
  AwaitedHedges: null,
  PresentTraders: null,
  SignsAs: null,
  AbsenceHaltAtUnixMilliseconds: null,
  LiftedHalts: [],
  LimitRaises: [],
  Hedges: null,
};

export const deskBeyondItsLimits: DeskQuotingMessage = {
  ...deskWithinItsLimits,
  Exposure: [
    { UnderlyingSymbol: "BTC", DollarDelta: "-4500000", VegaPerVolatilityPoint: "-2000" },
    { UnderlyingSymbol: "ETH", DollarDelta: "1000000", VegaPerVolatilityPoint: "300" },
  ],
  NetVegaPerVolatilityPoint: "-260000",
  WorstStressLoss: "4200000",
};
