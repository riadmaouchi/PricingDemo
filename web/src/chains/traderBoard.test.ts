import {
  applyTraderBoardMessage,
  measureOf,
  type TraderBoard,
  type TraderBoardMessage,
  TraderBoardMessageKind,
} from "./traderBoard";
import { traderBoardMessage } from "./traderBoardMessages.testkit";

const snapshotValues = {
  TheoreticalValue: [3_000, 2_800],
  Delta: [0.52, -0.48],
  BidPrice: [2_950, 2_760],
  AskPrice: [3_050, 2_840],
  MidImpliedVolatility: [0.551, 0.548],
};

function boardAfter(...messages: TraderBoardMessage[]): TraderBoard {
  let board: TraderBoard | null = null;
  for (const next of messages) {
    const application = applyTraderBoardMessage(board, next);
    if (!("board" in application)) {
      throw new Error("resynchronization required");
    }
    board = application.board;
  }
  if (board === null) {
    throw new Error("no board");
  }
  return board;
}

function delta(overrides: Parameters<typeof traderBoardMessage>[0]): TraderBoardMessage {
  return traderBoardMessage({
    Kind: TraderBoardMessageKind.Delta,
    Sequence: 2,
    BaseSequence: 1,
    Composition: null,
    MeasureNames: null,
    ...overrides,
  });
}

describe("applyTraderBoardMessage", () => {
  it("replaces the whole board with a snapshot and reads its measures by name", () => {
    const board = boardAfter(traderBoardMessage({ values: snapshotValues }));

    expect(measureOf(board, "TheoreticalValue")).toEqual([3_000, 2_800]);
    expect(measureOf(board, "MidImpliedVolatility")).toEqual([0.551, 0.548]);
    expect(board.ModelVolatility).toBe(0.55);
    expect(board.Forward).toBe(60_180);
  });

  it("keeps the venue names of the snapshot for the deltas that follow, and none when the snapshot names none", () => {
    const venues = ["deribit", "binance", "bybit", "okx"];
    const board = boardAfter(
      traderBoardMessage({ values: snapshotValues, VenueNames: venues }),
      delta({ values: snapshotValues }),
    );

    expect(board.VenueNames).toEqual(venues);
    expect(boardAfter(traderBoardMessage({ values: snapshotValues })).VenueNames).toEqual([]);
  });

  it("reads measures by the names the snapshot announced, whatever their order", () => {
    const names = ["Delta", "TheoreticalValue"];
    const board = boardAfter(
      traderBoardMessage({
        MeasureNames: names,
        Measures: [
          [0.52, -0.48],
          [3_000, 2_800],
        ],
      }),
    );

    expect(measureOf(board, "TheoreticalValue")).toEqual([3_000, 2_800]);
    expect(measureOf(board, "Rho")).toEqual([]);
  });

  it("applies only the changed options of a delta and keeps the others", () => {
    const board = boardAfter(
      traderBoardMessage({ values: snapshotValues }),
      delta({
        SpotPrice: 60_050,
        ChangedOptionIndices: [1],
        values: { TheoreticalValue: [2_780], Delta: [-0.47], BidPrice: [2_740], AskPrice: [2_820] },
      }),
    );

    expect(board.Sequence).toBe(2);
    expect(board.SpotPrice).toBe(60_050);
    expect(measureOf(board, "TheoreticalValue")).toEqual([3_000, 2_780]);
    expect(measureOf(board, "Delta")).toEqual([0.52, -0.47]);
    expect(measureOf(board, "BidPrice")).toEqual([2_950, 2_740]);
  });

  it("asks for resynchronization when a delta does not follow the last applied sequence", () => {
    const board = boardAfter(traderBoardMessage({}));

    expect(applyTraderBoardMessage(board, delta({ Sequence: 5, BaseSequence: 4 }))).toEqual({
      resynchronizationRequired: true,
    });
  });

  it("asks for resynchronization when a delta arrives before any snapshot", () => {
    expect(applyTraderBoardMessage(null, delta({}))).toEqual({ resynchronizationRequired: true });
  });

  it("asks for resynchronization when a snapshot carries no composition or no measure names", () => {
    expect(applyTraderBoardMessage(null, traderBoardMessage({ Composition: null }))).toEqual({
      resynchronizationRequired: true,
    });
    expect(applyTraderBoardMessage(null, traderBoardMessage({ MeasureNames: null }))).toEqual({
      resynchronizationRequired: true,
    });
  });

  it("does not mutate the previously applied board", () => {
    const first = boardAfter(traderBoardMessage({ values: snapshotValues }));

    applyTraderBoardMessage(first, delta({ ChangedOptionIndices: [0], values: { TheoreticalValue: [1] } }));

    expect(measureOf(first, "TheoreticalValue")).toEqual([3_000, 2_800]);
  });
});

describe("messages from another protocol version", () => {
  it("asks for a resynchronization instead of breaking on a snapshot without measure columns", () => {
    const legacySnapshot = {
      ...traderBoardMessage({ Sequence: 1 }),
      Measures: undefined,
      MeasureNames: undefined,
    } as unknown as TraderBoardMessage;

    expect(applyTraderBoardMessage(null, legacySnapshot)).toEqual({ resynchronizationRequired: true });
  });

  it("asks for a resynchronization when names and columns do not match", () => {
    const mismatched = {
      ...traderBoardMessage({ Sequence: 1 }),
      MeasureNames: ["TheoreticalValue"],
    } as TraderBoardMessage;

    expect(applyTraderBoardMessage(null, mismatched)).toEqual({ resynchronizationRequired: true });
  });

  it("asks for a resynchronization on a delta whose columns are missing", () => {
    const snapshot = applyTraderBoardMessage(null, traderBoardMessage({ Sequence: 1 }));
    const board = "board" in snapshot ? snapshot.board : null;
    const legacyDelta = {
      ...traderBoardMessage({
        Kind: TraderBoardMessageKind.Delta,
        Sequence: 2,
        BaseSequence: 1,
        Composition: null,
        MeasureNames: null,
      }),
      Measures: undefined,
    } as unknown as TraderBoardMessage;

    expect(applyTraderBoardMessage(board, legacyDelta)).toEqual({ resynchronizationRequired: true });
  });
});
