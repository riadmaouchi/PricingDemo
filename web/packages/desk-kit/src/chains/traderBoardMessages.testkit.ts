import { type OptionMeasure, optionMeasures, type TraderBoardMessage, TraderBoardMessageKind } from "./traderBoard";

export type MeasureValues = Partial<Record<OptionMeasure, number[]>>;

export function measuresFor(values: MeasureValues, optionCount: number): number[][] {
  return optionMeasures.map((measure) => values[measure] ?? Array.from({ length: optionCount }, () => Number.NaN));
}

export function traderBoardMessage(
  overrides: Partial<TraderBoardMessage> & { values?: MeasureValues },
): TraderBoardMessage {
  const { values, ...message } = overrides;
  const optionCount =
    message.Kind === TraderBoardMessageKind.Delta
      ? (message.ChangedOptionIndices?.length ?? 0)
      : (message.Composition?.OptionIds.length ?? 2);
  return {
    Kind: TraderBoardMessageKind.Snapshot,
    Sequence: 1,
    BaseSequence: 0,
    UnderlyingSymbol: "BTC",
    ExpiryDate: "2026-12-25",
    ValuedAtUnixMilliseconds: 1_000,
    SpotPrice: 60_000,
    SpotQuotedAtUnixMilliseconds: 1_000,
    PricingParametersVersion: 1,
    ModelVolatility: 0.55,
    Forward: 60_180,
    IsSpotStale: false,
    IsExpired: false,
    VenueNames: null,
    Composition: { OptionIds: ["call-60000", "put-60000"], IsCall: [true, false], Strikes: [60_000, 60_000] },
    MeasureNames: [...optionMeasures],
    ChangedOptionIndices: [],
    Measures: measuresFor(values ?? {}, optionCount),
    ...message,
  };
}
