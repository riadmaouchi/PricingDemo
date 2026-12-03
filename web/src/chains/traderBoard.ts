import type * as Wire from "../wire/deskWire.generated";

export const TraderBoardMessageKind = { Snapshot: "Snapshot", Delta: "Delta" } as const satisfies Record<
  Wire.TraderBoardMessageKind,
  Wire.TraderBoardMessageKind
>;

export const optionMeasures = [
  "TheoreticalValue",
  "Delta",
  "Gamma",
  "Vega",
  "Theta",
  "Rho",
  "BidPrice",
  "AskPrice",
  "BidImpliedVolatility",
  "MidImpliedVolatility",
  "AskImpliedVolatility",
  "MarkImpliedVolatility",
  "TickSize",
  "BidAmount",
  "AskAmount",
  "ModelVolatility",
  "BidVenue",
  "AskVenue",
  "DeskFairValue",
  "DeskVolatility",
] as const;

export type OptionMeasure = (typeof optionMeasures)[number];

type OptionChainComposition = Wire.OptionChainComposition;

export type TraderBoardMessage = Wire.TraderBoardMessage;

export type TraderBoard = Omit<
  TraderBoardMessage,
  "Kind" | "BaseSequence" | "Composition" | "MeasureNames" | "ChangedOptionIndices" | "VenueNames"
> & {
  Composition: OptionChainComposition;
  MeasureNames: string[];
  VenueNames: string[];
};

export type BoardApplication = { board: TraderBoard } | { resynchronizationRequired: true };

export function measureOf(board: TraderBoard, measure: OptionMeasure): number[] {
  return board.Measures[board.MeasureNames.indexOf(measure)] ?? [];
}

function hasMeasureColumns(message: TraderBoardMessage): boolean {
  return (
    Array.isArray(message.Measures) &&
    message.Measures.every(Array.isArray) &&
    Array.isArray(message.ChangedOptionIndices)
  );
}

export function applyTraderBoardMessage(board: TraderBoard | null, message: TraderBoardMessage): BoardApplication {
  if (!hasMeasureColumns(message)) {
    return { resynchronizationRequired: true };
  }
  if (message.Kind === TraderBoardMessageKind.Snapshot) {
    if (
      !message.Composition ||
      !Array.isArray(message.MeasureNames) ||
      message.MeasureNames.length !== message.Measures.length
    ) {
      return { resynchronizationRequired: true };
    }
    return {
      board: {
        ...message,
        Composition: message.Composition,
        MeasureNames: message.MeasureNames,
        VenueNames: message.VenueNames ?? [],
      },
    };
  }
  if (board === null || message.BaseSequence !== board.Sequence || message.Measures.length !== board.Measures.length) {
    return { resynchronizationRequired: true };
  }
  const measures = board.Measures.map((values, measureIndex) => {
    const updated = [...values];
    const changed = message.Measures[measureIndex] ?? [];
    message.ChangedOptionIndices.forEach((optionIndex, position) => {
      updated[optionIndex] = changed[position] ?? Number.NaN;
    });
    return updated;
  });
  return {
    board: {
      ...board,
      Sequence: message.Sequence,
      ValuedAtUnixMilliseconds: message.ValuedAtUnixMilliseconds,
      SpotPrice: message.SpotPrice,
      SpotQuotedAtUnixMilliseconds: message.SpotQuotedAtUnixMilliseconds,
      PricingParametersVersion: message.PricingParametersVersion,
      ModelVolatility: message.ModelVolatility,
      Forward: message.Forward ?? Number.NaN,
      IsSpotStale: message.IsSpotStale,
      IsExpired: message.IsExpired,
      Measures: measures,
    },
  };
}
