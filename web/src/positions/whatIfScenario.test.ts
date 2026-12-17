import type { DeskGreeks } from "./positionMarks";
import {
  gridSpotMovesInPercent,
  gridVolatilityMovesInPoints,
  isWithinBounds,
  neutralScenario,
  readWhatIfScenario,
  scenarioGridOf,
  scenarioProfitAndLossOf,
} from "./whatIfScenario";

const greeks: DeskGreeks = { delta: -2, gamma: 0.001, vega: -150, theta: 40, positionsOnTheChain: 3 };

describe("what-if scenario", () => {
  it("moves the desk position by each greek and adds them up", () => {
    const outcome = scenarioProfitAndLossOf(greeks, 60_000, {
      spotMovePercent: 5,
      volatilityMovePoints: 2,
      daysAhead: 3,
    });

    expect(outcome.delta).toBeCloseTo(-2 * 3_000);
    expect(outcome.gamma).toBeCloseTo(0.5 * 0.001 * 3_000 * 3_000);
    expect(outcome.vega).toBeCloseTo(-300);
    expect(outcome.theta).toBeCloseTo(120);
    expect(outcome.total).toBeCloseTo(-6_000 + 4_500 - 300 + 120);
  });

  it("leaves the position unchanged in the neutral scenario", () => {
    expect(scenarioProfitAndLossOf(greeks, 60_000, neutralScenario).total).toBe(0);
  });

  it("lays out the grid with one row per volatility move and one column per spot move", () => {
    const grid = scenarioGridOf(greeks, 60_000, 1);

    expect(grid).toHaveLength(gridVolatilityMovesInPoints.length);
    expect(grid[0]).toHaveLength(gridSpotMovesInPercent.length);
    expect(grid[1]?.[3]).toBeCloseTo(40);
    expect(grid[2]?.[6]).toBeCloseTo(
      scenarioProfitAndLossOf(greeks, 60_000, { spotMovePercent: 10, volatilityMovePoints: 5, daysAhead: 1 }).total,
    );
    expect(grid[0]?.[0]).toBeCloseTo(
      scenarioProfitAndLossOf(greeks, 60_000, { spotMovePercent: -10, volatilityMovePoints: -5, daysAhead: 1 }).total,
    );
  });

  it("keeps each field within its bounds", () => {
    expect(isWithinBounds("spotMovePercent", 50)).toBe(true);
    expect(isWithinBounds("spotMovePercent", -50.01)).toBe(false);
    expect(isWithinBounds("volatilityMovePoints", -30)).toBe(true);
    expect(isWithinBounds("volatilityMovePoints", 30.5)).toBe(false);
    expect(isWithinBounds("daysAhead", 0)).toBe(true);
    expect(isWithinBounds("daysAhead", -1)).toBe(false);
    expect(isWithinBounds("daysAhead", 365)).toBe(true);
    expect(isWithinBounds("daysAhead", 366)).toBe(false);
    expect(isWithinBounds("daysAhead", Number.NaN)).toBe(false);
  });

  it("reads a saved scenario, falling back to neutral for anything missing, out of bounds or unreadable", () => {
    expect(readWhatIfScenario(JSON.stringify({ spotMovePercent: -5, volatilityMovePoints: 3, daysAhead: 7 }))).toEqual({
      spotMovePercent: -5,
      volatilityMovePoints: 3,
      daysAhead: 7,
    });
    expect(readWhatIfScenario(JSON.stringify({ spotMovePercent: 80, volatilityMovePoints: "3" }))).toEqual(
      neutralScenario,
    );
    expect(readWhatIfScenario("{")).toEqual(neutralScenario);
    expect(readWhatIfScenario(null)).toEqual(neutralScenario);
  });
});
