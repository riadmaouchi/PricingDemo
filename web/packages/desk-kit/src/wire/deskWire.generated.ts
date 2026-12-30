export type AtTheMoneyTermPointMessage = {
  YearsToExpiry: number;
  AtTheMoneyVolatility: number;
};

export type AutoPricingRuleMessage = {
  UnderlyingSymbol: string | null;
  MinimumQuantity: string;
  HalfSpreadInTicks: number;
  SkewInTicks: number;
  MinimumEdgeInTicks: number;
  MinimumAbsoluteDelta: number | null;
  MaximumAbsoluteDelta: number | null;
  ClientTier: string | null;
  MaximumInventorySkewInTicks: number;
  MaximumVegaSkewInTicks: number;
  EventWideningInTicks: number;
};

export type AutoPricingRulesMessage = {
  Rules: AutoPricingRuleMessage[];
  IsFromConfiguration: boolean;
  ChangedBy: string | null;
  ChangedAtUnixMilliseconds: number | null;
  ClientTiers: ClientTierMessage[];
};

export type AwaitedHedgeMessage = {
  HedgeId: string;
  UnderlyingSymbol: string;
  Side: string;
  Units: string;
};

export type BlotterChangesMessage = {
  IsSnapshot: boolean;
  Changed: QuoteStreamMessage[];
  Removed: string[];
};

export type BookRiskMessage = {
  WorstLoss: number;
  ResultOfAMoveOnceHedged: number;
};

export type ClientTierMessage = {
  ClientId: string;
  Tier: string;
};

export type CrisisMessage = {
  Name: string;
  FirstDay: string;
  LastDay: string;
  ProfitAndLoss: number;
};

export type DayOfLossMessage = {
  Day: string;
  ProfitAndLoss: number;
};

export type DeltaHedgeMessage = {
  Side: string;
  Units: string;
  Price: string;
};

export type DeskExpiryVegaMessage = {
  UnderlyingSymbol: string;
  ExpiryDate: string;
  VegaPerVolatilityPoint: string;
};

export type DeskExposureMessage = {
  UnderlyingSymbol: string;
  DollarDelta: string;
  VegaPerVolatilityPoint: string;
};

export type DeskHedgeMessage = {
  HedgeId: string;
  UnderlyingSymbol: string;
  Side: string;
  Units: string;
  Price: string;
  Venue: string;
  ExecutedAtUnixMilliseconds: number;
  DecidedBy: string;
  Fees: string;
  Shares: HedgeVenueShareMessage[];
  Routing: HedgeRoutingMessage | null;
};

export type DeskLiftedHaltMessage = {
  HaltedAtUnixMilliseconds: number;
  HaltedBy: string;
  Reason: string;
  LiftedAtUnixMilliseconds: number;
  LiftedBy: string;
};

export type DeskLimitRaiseMessage = {
  RaiseId: string;
  Limit: string;
  UsualLimit: string;
  RaisedTo: string;
  Reason: string;
  AskedBy: string;
  AskedAtUnixMilliseconds: number;
  EndsAtUnixMilliseconds: number;
  ApprovedBy: string | null;
  MayApprove: boolean;
};

export type DeskNearExpiryLossMessage = {
  UnderlyingSymbol: string;
  ExpiryDate: string;
  Loss: string;
};

export type DeskPricingMessage = {
  VolatilityShift: number;
  PricedWith: LegPricingMessage[];
  DeskDollarDeltaIfClientBuys: string;
  DeskVegaIfClientBuys: string;
};

export type DeskQuotingMessage = {
  IsHalted: boolean;
  HaltedAtUnixMilliseconds: number | null;
  HaltedBy: string | null;
  Reason: string | null;
  Exposure: DeskExposureMessage[];
  NetVegaPerVolatilityPoint: string;
  MaximumNetDollarDeltaPerUnderlying: string;
  MaximumNetVegaPerVolatilityPoint: string;
  AbsenceHaltAtUnixMilliseconds: number | null;
  Hedges: DeskHedgeMessage[] | null;
  WorstStressLoss: string;
  MaximumStressLoss: string;
  LargestExpiryVega: DeskExpiryVegaMessage | null;
  MaximumNetVegaPerExpiry: string;
  LargestNearExpiryLoss: DeskNearExpiryLossMessage | null;
  NearExpiryLossToWarnAt: string;
  LiftedHalts: DeskLiftedHaltMessage[] | null;
  LimitRaises: DeskLimitRaiseMessage[] | null;
  AwaitedHedges: AwaitedHedgeMessage[] | null;
  PresentTraders: string[] | null;
  SignsAs: string | null;
};

export type DeskStressMessage = {
  MeasuredAtUnixMilliseconds: number;
  SpotMovesInPercent: number[];
  VolatilityMovesInPoints: number[];
  Underlyings: UnderlyingStressMessage[];
  DeskProfitAndLoss: number[];
  WorstMove: number | null;
};

export type DeskVolatilityMarksChangeMessage = {
  IsAccepted: boolean;
  Rejection: string | null;
  Marks: DeskVolatilityMarksMessage;
};

export type DeskVolatilityMarksMessage = {
  ExpiryDate: string;
  AtTheMoneyShift: number;
  SkewShift: number;
  Version: number;
  Revisions: DeskVolatilityMarksRevisionMessage[];
};

export type DeskVolatilityMarksRevisionMessage = {
  Version: number;
  AtTheMoneyShift: number;
  SkewShift: number;
  ChangedBy: string;
  ChangedAtUnixMilliseconds: number;
  Reason: string | null;
};

export type HedgeChildOrderMessage = {
  Venue: string;
  Units: string;
  LimitPrice: string;
  SentAtUnixMilliseconds: number;
  State: string;
  Filled: string;
  Price: string;
  Rejection: string | null;
};

export type HedgeCostMessage = {
  AtOnce: number | null;
  OverTime: number | null;
};

export type HedgeOrderMessage = {
  OrderId: string;
  UnderlyingSymbol: string;
  Side: string;
  Units: string;
  Strategy: string;
  StartsAtUnixMilliseconds: number;
  EndsAtUnixMilliseconds: number;
  LimitPrice: string | null;
  State: string;
  Filled: string;
  AveragePrice: string | null;
  ArrivalPrice: string | null;
  TimeWeightedPrice: string | null;
  BenchmarkSource: string;
  SliceCount: number;
  Refusal: string | null;
  Actions: string[];
  ParticipationRate: string | null;
  ShownSize: string | null;
  FollowsVolumeProfile: boolean;
  Fees: string;
};

export type HedgeOrderRequestMessage = {
  UnderlyingSymbol: string;
  Side: string;
  Units: string;
  Strategy: string;
  DurationInMinutes: number;
  LimitPrice: string | null;
  ParticipationRate: string | null;
  ShownSize: string | null;
};

export type HedgeOutcomeMessage = {
  IsExecuted: boolean;
  Refusal: string | null;
  Hedge: DeskHedgeMessage | null;
};

export type HedgeResultMessage = {
  Result: string | null;
  UnderlyingsNotMeasured: string[];
  Underlyings: HedgeResultOfUnderlyingMessage[] | null;
};

export type HedgeResultOfUnderlyingMessage = {
  UnderlyingSymbol: string;
  Result: string | null;
};

export type HedgeRoutingMessage = {
  UnitsAsked: string;
  BestVenue: HedgeVenueShareMessage | null;
  SavedAgainstBestVenue: string | null;
  Orders: HedgeChildOrderMessage[];
};

export type HedgeVenueShareMessage = {
  Venue: string;
  Units: string;
  Price: string;
  Fees: string;
};

export type HedgingOptionMessage = {
  OptionId: string;
  ExpiryDate: string;
  Strike: number;
  Right: string;
};

export type HeldDeskMarksMessage = {
  UnderlyingSymbol: string;
  ExpiryDate: string;
  AtTheMoneyShift: number;
  SkewShift: number;
  ChangedBy: string;
  BackToTheMarketAtUnixMilliseconds: number;
};

export type HistoricalLossesMessage = {
  Days: number;
  FirstDay: string;
  LastDay: string;
  At95Percent: number;
  At99Percent: number;
  ExpectedShortfall: number;
  WorstDays: DayOfLossMessage[];
};

export type LastLookHitMessage = {
  AtUnixMilliseconds: number;
  Side: string;
  SeenVersion: number;
  SeenPrice: string | null;
  ServedVersion: number | null;
  ServedPrice: string | null;
  Outcome: string;
  ImprovementForTheClient: string | null;
  Refusal: string | null;
};

export type LastLookMessage = {
  QuoteValidityMilliseconds: number;
  MarketDataToleranceMilliseconds: number;
  Hits: LastLookHitMessage[];
};

export type LegPricingMessage = {
  OptionId: string;
  TheoreticalValue: number;
  ModelVolatility: number;
  Vega: number;
  Forward: number;
  SpotPrice: number;
  ParametersVersion: number;
  VolatilitySource: string;
  CarrySource: string;
  MarketTheoreticalValue: number;
  DeskMarksVersion: number;
  ScreenBid: string | null;
  ScreenAsk: string | null;
};

export type LegQuoteMessage = {
  OptionId: string;
  Bid: string;
  Ask: string;
};

export type OptionChainComposition = {
  OptionIds: string[];
  IsCall: boolean[];
  Strikes: number[];
};

export type OptionRouteMessage = {
  Quantity: string;
  QuantityWithoutVenue: string;
  AveragePrice: number | null;
  FeesInDollars: number;
  Shares: OptionRouteShareMessage[];
};

export type OptionRouteShareMessage = {
  Venue: string;
  Quantity: string;
  Price: number;
  FeesInDollars: number;
  PremiumCurrencies: string[];
};

export type OptionRoutingMessage = {
  Route: OptionRouteMessage;
  BestSingleVenue: OptionRouteMessage | null;
  SavedInDollars: number | null;
};

export type ParentOrderMessage = {
  OrderId: string;
  ClientId: string;
  ClientName: string | null;
  OptionId: string;
  UnderlyingSymbol: string;
  ExpiryDate: string;
  Strike: string;
  Right: string;
  Side: string;
  Quantity: string;
  StartsAtUnixMilliseconds: number;
  EndsAtUnixMilliseconds: number;
  LimitPrice: string | null;
  State: string;
  QuantityDone: string;
  AveragePrice: string | null;
  OpenChildRequest: string | null;
  Trades: ParentOrderTradeMessage[];
  Refusal: string | null;
  Actions: string[];
};

export type ParentOrderTradeMessage = {
  RequestId: string;
  Quantity: string;
  Price: string;
  AtUnixMilliseconds: number;
};

export type PricingInputsMessage = {
  ParametersVersion: number;
  ParametersVolatility: number;
  ParametersRiskFreeRate: number;
  ParametersDividendYield: number;
  ForcesVolatility: boolean;
  ForcesCarry: boolean;
  SpotPrice: number;
  YearsToExpiry: number;
  Forward: number;
  VolatilitySource: string;
  SmileStrikes: number;
  AtTheMoneyVolatility: number;
  CarrySource: string;
  PairedStrikes: number;
  RiskFreeRate: number;
  DividendYield: number;
  DiscountFactor: number;
  FuturesVenues: number;
};

export type PricingSheetRowMessage = {
  UnderlyingSymbol: string;
  ExpiryDate: string;
  Strike: number;
  Right: string;
  Volatility: number | null;
};

export type PricingSheetValueMessage = {
  Source: string;
  Refusal: string | null;
  TheoreticalValue: number;
  DeskFairValue: number;
  Delta: number;
  Gamma: number;
  Vega: number;
  Theta: number;
  BidPrice: number;
  AskPrice: number;
  ModelVolatility: number;
  Forward: number;
  DeskVolatility: number;
};

export type QuoteAcceptanceMessage = {
  IsAccepted: boolean;
  Rejection: string | null;
  TradeId: string | null;
  Price: string | null;
  AcceptableQuantity: string | null;
};

export type QuoteDecisionMessage = {
  AtUnixMilliseconds: number;
  DecidedBy: string;
  Kind: string;
  Detail: string;
};

export type QuoteStreamMessage = {
  RequestId: string;
  ClientId: string;
  OptionId: string;
  UnderlyingSymbol: string;
  ExpiryDate: string;
  Strike: string;
  Right: string;
  Quantity: string;
  Status: string;
  Mode: string;
  HalfSpreadInTicks: number;
  SkewInTicks: number;
  Bid: string | null;
  Ask: string | null;
  QuoteVersion: number;
  ValidUntilUnixMilliseconds: number | null;
  TheoreticalValue: number;
  TickSize: string;
  ExpiresAtUnixMilliseconds: number;
  TradeSide: string | null;
  TradePrice: string | null;
  SizeTicksOnBid: number;
  SizeTicksOnAsk: number;
  ScreenBid: string | null;
  ScreenAsk: string | null;
  RejectionReason: string | null;
  Decisions: QuoteDecisionMessage[];
  StrategyName: string;
  Legs: StrategyLegMessage[];
  DeskPricing: DeskPricingMessage | null;
  ClientName: string | null;
  ScreenMidAtTrade: string | null;
  HedgesDelta: boolean;
  DeltaHedge: DeltaHedgeMessage | null;
  ManualLegQuotes: LegQuoteMessage[] | null;
  LastLook: LastLookMessage | null;
  Actions: string[] | null;
  HandledBy: string | null;
};

export type ReplayedCrisesMessage = {
  Underlyings: string[];
  Lines: CrisisMessage[];
};

export type RiskAfterTradeMessage = {
  Before: BookRiskMessage;
  After: BookRiskMessage;
  IsEstimated: boolean;
  Refusal: string | null;
};

export type SpotHistoryMessage = {
  SampledAtUnixMilliseconds: number[];
  Prices: number[];
  PriceADayBefore: number | null;
  Spot: number | null;
};

export type StablecoinPegMessage = {
  Token: string;
  ReferenceCurrency: string;
  PriceInReference: number | null;
  Deviation: number | null;
  QuotedAtUnixMilliseconds: number | null;
  Status: string;
};

export type StrategyLegMessage = {
  OptionId: string;
  Strike: string;
  Right: string;
  Ratio: number;
  Direction: string;
  ExpiryDate: string | null;
};

export type StressHedgeMessage = {
  Option: HedgingOptionMessage | null;
  OptionContracts: number;
  UnderlyingUnits: number;
  WorstLoss: number;
  Cost: number;
};

export type StressHedgesMessage = {
  UnderlyingSymbol: string;
  MeasuredAtUnixMilliseconds: number;
  WorstLoss: number;
  DeltaOnly: StressHedgeMessage;
  UnderlyingOnly: StressHedgeMessage;
  WithAnOption: StressHedgeMessage[];
};

export type TradeRiskMessage = {
  IfClientBuys: RiskAfterTradeMessage;
  IfClientSells: RiskAfterTradeMessage;
};

export type TraderBoardMessage = {
  Kind: TraderBoardMessageKind;
  Sequence: number;
  BaseSequence: number;
  UnderlyingSymbol: string;
  ExpiryDate: string;
  ValuedAtUnixMilliseconds: number;
  SpotPrice: number;
  SpotQuotedAtUnixMilliseconds: number;
  PricingParametersVersion: number;
  ModelVolatility: number;
  Forward: number;
  IsSpotStale: boolean;
  IsExpired: boolean;
  Composition: OptionChainComposition | null;
  MeasureNames: string[] | null;
  ChangedOptionIndices: number[];
  Measures: number[][];
  VenueNames: string[] | null;
};

export type TraderBoardMessageKind = "Snapshot" | "Delta";

export type UnderlyingStressMessage = {
  UnderlyingSymbol: string;
  ProfitAndLoss: number[];
  EstimatedExpiries: string[];
  WorstMove: number | null;
};

export type ValueAtRiskMessage = {
  MeasuredAtUnixMilliseconds: number;
  Losses: HistoricalLossesMessage | null;
  CoveredUnderlyings: string[];
  UnderlyingsWithoutHistory: string[];
  EstimatedUnderlyings: string[];
  Crises: ReplayedCrisesMessage | null;
};

export type VenueHealthMessage = {
  Venue: string;
  SpotPrice: number;
  SpotQuotedAtUnixMilliseconds: number | null;
  IsSpotFresh: boolean;
  OptionsQuotedAtUnixMilliseconds: number | null;
  QuotedExpiries: number;
  AreOptionsFresh: boolean;
};

export type VolatilityTermPointMessage = {
  YearsToExpiry: number;
  AtTheMoneyVolatility: number;
  RiskReversal25Delta: number | null;
  Butterfly25Delta: number | null;
};

export type VolatilityTermStructureMessage = {
  ComparedAtUnixMilliseconds: number;
  Points: VolatilityTermPointMessage[];
};

export type OptionChainHubInvocations = {
  ChangeDeskVolatilityMarks: (
    underlyingSymbol: string,
    expiryDate: string,
    atTheMoneyShift: number,
    skewShift: number,
    expectedVersion: number,
    reason: string | null,
  ) => DeskVolatilityMarksChangeMessage;
  DescribeAtTheMoneyTermStructure: (underlyingSymbol: string) => AtTheMoneyTermPointMessage[];
  DescribeDeskVolatilityMarks: (underlyingSymbol: string, expiryDate: string) => DeskVolatilityMarksMessage;
  DescribeHeldDeskMarks: (underlyingSymbol: string) => HeldDeskMarksMessage[];
  DescribeOptionRoute: (
    underlyingSymbol: string,
    expiryDate: string,
    optionId: string,
    isToBuy: boolean,
    quantity: string,
  ) => OptionRoutingMessage | null;
  DescribePricingInputs: (underlyingSymbol: string, expiryDate: string) => PricingInputsMessage | null;
  DescribeSpotHistory: (underlyingSymbol: string) => SpotHistoryMessage;
  DescribeStablecoinPegs: () => StablecoinPegMessage[];
  DescribeVenues: (underlyingSymbol: string) => VenueHealthMessage[];
  DescribeVolatilityTermStructure: (underlyingSymbol: string) => VolatilityTermStructureMessage | null;
  ValueSheetRows: (rows: PricingSheetRowMessage[]) => PricingSheetValueMessage[];
};

export type OptionChainHubStreams = {
  StreamTheoreticalValues: (underlyingSymbol: string, expiryDate: string) => TraderBoardMessage;
};

export type QuoteRequestHubInvocations = {
  Accept: (requestId: string, quoteVersion: number, side: string, seenPrice: string | null) => QuoteAcceptanceMessage;
  AcceptPart: (
    requestId: string,
    quoteVersion: number,
    side: string,
    seenPrice: string | null,
    quantity: string,
  ) => QuoteAcceptanceMessage;
  AdjustAutomaticPricing: (requestId: string, halfSpreadInTicks: number, skewInTicks: number) => void;
  ApproveLimitRaise: (raiseId: string) => string | null;
  AskLimitRaise: (limit: string, raisedTo: string, reason: string) => string | null;
  Cancel: (requestId: string) => void;
  CancelHedgeOrder: (orderId: string) => HedgeOrderMessage;
  DescribeAutoPricingRules: () => AutoPricingRulesMessage;
  DescribeDesk: () => DeskQuotingMessage;
  DescribeDeskParentOrders: () => ParentOrderMessage[];
  DescribeDeskStress: () => DeskStressMessage;
  DescribeHedgeOrders: () => HedgeOrderMessage[];
  DescribeHedgeResult: (sinceUnixMilliseconds: number) => HedgeResultMessage;
  DescribeParentOrders: () => ParentOrderMessage[];
  DescribeTradeRisk: (requestId: string) => TradeRiskMessage | null;
  DescribeValueAtRisk: () => ValueAtRiskMessage;
  EndLimitRaise: (raiseId: string) => string | null;
  EstimateHedgeCost: (
    underlyingSymbol: string,
    side: string,
    units: string,
    durationInMinutes: number,
  ) => HedgeCostMessage;
  HaltQuoting: (reason: string) => number;
  HandOver: (requestId: string, colleague: string) => void;
  Hedge: (underlyingSymbol: string, side: string, units: string) => HedgeOutcomeMessage;
  PauseHedgeOrder: (orderId: string) => HedgeOrderMessage;
  PauseParentOrder: (orderId: string) => ParentOrderMessage;
  PriceByLeg: (requestId: string, legs: LegQuoteMessage[]) => void;
  PriceManually: (requestId: string, bid: string | null, ask: string | null) => void;
  ProposeStressHedges: (underlyingSymbol: string) => StressHedgesMessage | null;
  Pull: (requestId: string) => void;
  Reject: (requestId: string, reason: string) => void;
  Release: (requestId: string) => void;
  ReportPresence: () => void;
  RequestStrategy: (
    strategyName: string,
    underlyingSymbol: string,
    expiryDate: string,
    legs: StrategyLegMessage[],
    quantity: string,
    hedgesDelta: boolean,
  ) => QuoteStreamMessage;
  RequestStream: (
    optionId: string,
    underlyingSymbol: string,
    expiryDate: string,
    strike: string,
    right: string,
    quantity: string,
    hedgesDelta: boolean,
  ) => QuoteStreamMessage;
  Resume: (requestId: string) => void;
  ResumeHedgeOrder: (orderId: string) => HedgeOrderMessage;
  ResumeParentOrder: (orderId: string) => ParentOrderMessage;
  ResumeQuoting: () => void;
  SetAutoPricingRules: (rules: AutoPricingRuleMessage[]) => string | null;
  SetClientTier: (clientId: string, tier: string | null) => string | null;
  ShiftVolatility: (requestId: string, volatilityPoints: number) => void;
  StartHedgeOrder: (request: HedgeOrderRequestMessage) => HedgeOrderMessage;
  StartParentOrder: (
    optionId: string,
    underlyingSymbol: string,
    expiryDate: string,
    strike: string,
    right: string,
    side: string,
    quantity: string,
    quantityStep: string,
    durationInMinutes: number,
    limitPrice: string | null,
  ) => ParentOrderMessage;
  StopOwnParentOrder: (orderId: string) => ParentOrderMessage;
  StopParentOrder: (orderId: string) => ParentOrderMessage;
  TakeOn: (requestId: string) => void;
};

export type QuoteRequestHubStreams = {
  WatchBlotter: () => BlotterChangesMessage;
  WatchStream: (requestId: string) => QuoteStreamMessage;
};
