import { describe, expect, it } from "vitest";
import type { DeskPosition, ValuationPoint } from "./positionMarks";
import {
  hedgeResultOf,
  type ResultReference,
  readResultReference,
  resultSinceReferenceOf,
} from "./resultSinceReference";

const expiryDate = "2027-01-29";

const position = (overrides: Partial<DeskPosition> = {}): DeskPosition => ({
  optionId: "call",
  underlyingSymbol: "BTC",
  expiryDate,
  strike: 60_000,
  right: "Call",
  netQuantity: 2,
  averageOpenPrice: 900,
  realizedProfitAndLoss: 50,
  tradeCount: 1,
  lastTradedAt: null,
  ...overrides,
});

const valued = (deskFair: number, spot = 60_000, optionIds = ["call"]): Record<string, ValuationPoint> => ({
  [expiryDate]: {
    valuedAt: 1_800_000_000_000,
    spot,
    options: Object.fromEntries(
      optionIds.map((optionId) => [
        optionId,
        { theoretical: deskFair, deskFair, delta: 0.5, gamma: 0.0001, vega: 5_000, theta: 0, modelVolatility: 0.5 },
      ]),
    ),
  },
});

const reference = (overrides: Partial<ResultReference> = {}): ResultReference => ({
  takenAt: 1_800_000_000_000,
  dayStart: 1_799_990_000_000,
  positions: [position()],
  chains: valued(1_000),
  hedges: -40,
  ...overrides,
});

describe("result of the book since a reference", () => {
  it("explains the positions held at the reference and adds the hedges", () => {
    const result = resultSinceReferenceOf(reference(), [position()], valued(1_060, 60_100), -140);

    expect(result.delta).toBeCloseTo(100, 6);
    expect(result.gamma).toBeCloseTo(1, 6);
    expect(result.unexplained).toBeCloseTo(19, 6);
    expect(result.trades).toBeCloseTo(0, 6);
    expect(result.hedges).toBe(-100);
    expect(result.total).toBeCloseTo(20, 6);
    expect(result).toMatchObject({ areHedgesKnown: true, optionsNotMeasured: 0 });
  });

  it("counts what a trade since then brought apart from the move of what was held", () => {
    const after = position({ netQuantity: 1, realizedProfitAndLoss: 50 + (1_080 - 900) });
    const result = resultSinceReferenceOf(reference(), [after], valued(1_060), -40);

    expect(result.unexplained).toBeCloseTo(120, 6);
    expect(result.trades).toBeCloseTo(20, 6);
    expect(result.total).toBeCloseTo(140, 6);
  });

  it("gives an option traded for the first time since then to the trades", () => {
    const sold = position({
      optionId: "new",
      netQuantity: -3,
      averageOpenPrice: 1_010,
      realizedProfitAndLoss: 0,
    });
    const result = resultSinceReferenceOf(reference(), [position(), sold], valued(1_000, 60_000, ["call", "new"]), -40);

    expect(result.trades).toBeCloseTo(30, 6);
    expect(result.total).toBeCloseTo(30, 6);
  });

  it("gives a position closed or settled since then to the trades, even once its chain is gone", () => {
    const settled = position({ netQuantity: 0, realizedProfitAndLoss: 300 });
    const result = resultSinceReferenceOf(reference(), [settled], {}, -40);

    expect(result.trades).toBeCloseTo(300 - (50 + 2 * 100), 6);
    expect(result.total).toBeCloseTo(50, 6);
  });

  it("leaves out and counts an option without a price now or at the reference", () => {
    expect(resultSinceReferenceOf(reference(), [position()], {}, -40)).toMatchObject({
      optionsNotMeasured: 1,
      total: 0,
      trades: 0,
    });
    expect(resultSinceReferenceOf(reference({ chains: {} }), [position()], valued(1_000), -40)).toMatchObject({
      optionsNotMeasured: 1,
      total: 0,
    });
  });

  it("says the hedges are not known when either reading is missing", () => {
    const now = [position()];
    expect(resultSinceReferenceOf(reference(), now, valued(1_000), null)).toMatchObject({
      areHedgesKnown: false,
      hedges: 0,
      total: 0,
    });
    expect(resultSinceReferenceOf(reference({ hedges: null }), now, valued(1_000), 10).areHedgesKnown).toBe(false);
  });

  it("reads the hedges of one underlying, zero without a hedge and nothing when one is not measured", () => {
    const message = {
      Result: null,
      UnderlyingsNotMeasured: ["ETH"],
      Underlyings: [
        { UnderlyingSymbol: "BTC", Result: "12.5" },
        { UnderlyingSymbol: "ETH", Result: null },
      ],
    };
    expect(["BTC", "ETH", "SOL"].map((underlying) => hedgeResultOf(message, underlying))).toEqual([12.5, null, 0]);
    expect(hedgeResultOf({ ...message, Underlyings: null }, "BTC")).toBeNull();
    expect(hedgeResultOf(null, "BTC")).toBeNull();
  });

  it("reads a kept reference of the same day only, and nothing from a text it does not know", () => {
    const kept = reference();
    const text = JSON.stringify(kept);
    expect(readResultReference(text, kept.dayStart)).toEqual(kept);
    expect(readResultReference(JSON.stringify({ ...kept, hedges: null }), kept.dayStart)?.hedges).toBeNull();
    expect(readResultReference(text, kept.dayStart + 1)).toBeNull();
    for (const unknown of [
      null,
      "3",
      "{",
      "{}",
      ...["takenAt", "dayStart", "positions", "chains", "hedges"].map((field) =>
        JSON.stringify({ ...kept, [field]: "x" }),
      ),
      JSON.stringify({ ...kept, chains: null }),
    ]) {
      expect(readResultReference(unknown, kept.dayStart)).toBeNull();
    }
  });
});
