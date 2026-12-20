import { describe, expect, it } from "vitest";
import { bookLadderOf, type ChainRisk } from "./riskLadder";

const chain = (expiryDate: string, delta: number, gamma: number, positionsOnTheChain = 1): ChainRisk => ({
  expiryDate,
  spot: 50_000,
  greeks: { delta, gamma, vega: 100, theta: -20, positionsOnTheChain },
});

describe("book risk ladder of an underlying", () => {
  it("values each expiry and the book at every spot move, second order in spot, nearest expiry first", () => {
    const ladder = bookLadderOf([chain("2027-03-26", -2, 0), chain("2026-12-25", 1, 0.0001)]);

    expect(ladder.expiries).toEqual(["2026-12-25", "2027-03-26"]);
    const upFive = ladder.rows.find((row) => row.spotMovePercent === 5);
    const move = 2_500;
    expect(upFive?.byExpiry).toEqual([move + 0.5 * 0.0001 * move * move, -2 * move]);
    expect(upFive?.total).toBeCloseTo(move + 0.5 * 0.0001 * move * move - 2 * move, 6);
    expect(ladder.rows.find((row) => row.spotMovePercent === 0)?.total).toBe(0);
    expect(ladder.delta).toEqual([1, -2]);
    expect(ladder.totalDelta).toBe(-1);
    expect(ladder.totalVegaPerPoint).toBe(200);
    expect(ladder.totalThetaPerDay).toBe(-40);
  });

  it("leaves out chains without a position or without a spot", () => {
    const withoutSpot = { ...chain("2027-06-25", 3, 0), spot: Number.NaN };

    const ladder = bookLadderOf([chain("2026-12-25", 1, 0, 0), withoutSpot, chain("2027-03-26", 1, 0)]);

    expect(ladder.expiries).toEqual(["2027-03-26"]);
  });

  it("shifts every rung by the vega of each expiry under a volatility shock", () => {
    const calm = bookLadderOf([chain("2026-12-25", 1, 0)]);
    const shocked = bookLadderOf([chain("2026-12-25", 1, 0)], 5);

    expect(
      shocked.rows.map(
        (row) => row.total - (calm.rows.find((same) => same.spotMovePercent === row.spotMovePercent)?.total ?? 0),
      ),
    ).toEqual(shocked.rows.map(() => 100 * 5));
  });
});
