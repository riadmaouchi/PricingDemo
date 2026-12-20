import { describe, expect, it } from "vitest";
import { bookExpiriesOf, waterfallOf } from "./bookRisk";
import type { DeskPosition, ProfitAndLossExplain } from "./positionMarks";

const explain = (parts: Partial<ProfitAndLossExplain>): ProfitAndLossExplain => ({
  delta: 0,
  gamma: 0,
  vega: 0,
  theta: 0,
  marks: 0,
  unexplained: 0,
  total: 0,
  positionsExplained: 1,
  ...parts,
});

function position(overrides: Partial<DeskPosition>): DeskPosition {
  return {
    optionId: "o",
    underlyingSymbol: "BTC",
    expiryDate: "2026-12-25",
    strike: 60_000,
    right: "Call",
    netQuantity: 1,
    averageOpenPrice: 100,
    realizedProfitAndLoss: 0,
    tradeCount: 1,
    lastTradedAt: null,
    ...overrides,
  };
}

describe("risk of the book", () => {
  it("stacks each part of the explain on the previous ones and ends with the total from zero", () => {
    const steps = waterfallOf(
      explain({ delta: 100, gamma: 20, vega: -50, theta: -20, marks: 0, unexplained: 0, total: 50 }),
    );

    expect(steps.map((step) => [step.part, step.from, step.to])).toEqual([
      ["delta", 0, 100],
      ["gamma", 100, 120],
      ["vega", 120, 70],
      ["theta", 70, 50],
      ["marks", 50, 50],
      ["unexplained", 50, 50],
      ["total", 0, 50],
    ]);
    expect(steps.map((step) => [step.leftPercent, step.widthPercent])).toEqual([
      [0, expect.closeTo(100 / 1.2, 9)],
      [expect.closeTo(100 / 1.2, 9), expect.closeTo(20 / 1.2, 9)],
      [expect.closeTo(70 / 1.2, 9), expect.closeTo(50 / 1.2, 9)],
      [expect.closeTo(50 / 1.2, 9), expect.closeTo(20 / 1.2, 9)],
      [expect.closeTo(50 / 1.2, 9), 0],
      [expect.closeTo(50 / 1.2, 9), 0],
      [0, expect.closeTo(50 / 1.2, 9)],
    ]);
  });

  it("places zero inside the scale when the book loses", () => {
    const steps = waterfallOf(explain({ delta: -30, vega: 10, total: -20 }));

    expect(steps[0]).toMatchObject({ from: 0, to: -30, leftPercent: 0, widthPercent: 100 });
    expect(steps.at(-1)).toMatchObject({ part: "total", leftPercent: expect.closeTo(100 / 3, 9) });
  });

  it("draws nothing on a flat explain", () => {
    expect(waterfallOf(explain({})).every((step) => step.leftPercent === 0 && step.widthPercent === 0)).toBe(true);
  });

  it("lists the expiries the book still holds, soonest first, with their underlyings, positions and contracts", () => {
    const now = Date.UTC(2026, 11, 20, 10);
    const expiries = bookExpiriesOf(
      [
        position({ optionId: "a", expiryDate: "2026-12-25", netQuantity: -3 }),
        position({ optionId: "b", expiryDate: "2026-12-25", underlyingSymbol: "ETH", netQuantity: 2 }),
        position({ optionId: "c", expiryDate: "2026-12-25", netQuantity: 1 }),
        position({ optionId: "d", expiryDate: "2026-12-20", netQuantity: 5 }),
        position({ optionId: "e", expiryDate: "2026-12-21", netQuantity: 0 }),
        position({ optionId: "f", expiryDate: "2026-12-21", netQuantity: 4 }),
      ],
      now,
    );

    expect(expiries).toEqual([
      {
        expiryDate: "2026-12-21",
        countdown: { kind: "days", days: 1 },
        underlyings: ["BTC"],
        openPositions: 1,
        contracts: 4,
      },
      {
        expiryDate: "2026-12-25",
        countdown: { kind: "days", days: 5 },
        underlyings: ["BTC", "ETH"],
        openPositions: 3,
        contracts: 6,
      },
    ]);
    expect(bookExpiriesOf([position({ expiryDate: "2026-12-20" })], Date.UTC(2026, 11, 20, 7))[0]?.countdown).toEqual({
      kind: "today",
    });
  });
});
