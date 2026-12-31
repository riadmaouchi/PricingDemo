import * as fc from "fast-check";
import { namedShocksOf, shockHedgeOf, shockOutcomesOf, worstOutcomeOf } from "./namedShocks";
import type { DeskGreeks } from "./positionMarks";
import { neutralScenario, readWhatIfScenario, scenarioProfitAndLossOf } from "./whatIfScenario";

const greeks: fc.Arbitrary<DeskGreeks> = fc.record({
  delta: fc.integer({ min: -500, max: 500 }),
  gamma: fc.integer({ min: -100, max: 100 }).map((hundredths) => hundredths / 10_000),
  vega: fc.integer({ min: -50_000, max: 50_000 }),
  theta: fc.integer({ min: -50_000, max: 50_000 }),
  positionsOnTheChain: fc.constant(1),
});
const spots = fc.integer({ min: 1, max: 200_000 });
const scenarios = fc.record({
  spotMovePercent: fc.integer({ min: -50, max: 50 }),
  volatilityMovePoints: fc.integer({ min: -30, max: 30 }),
  daysAhead: fc.integer({ min: 0, max: 365 }),
});

describe("scenarios on the positions of the desk", () => {
  it("earn or lose nothing when nothing moves", () => {
    fc.assert(
      fc.property(greeks, spots, (held, spot) => {
        expect(scenarioProfitAndLossOf(held, spot, neutralScenario).total).toBeCloseTo(0, 9);
      }),
    );
  });

  it("add up from one book to two books held together", () => {
    fc.assert(
      fc.property(greeks, greeks, spots, scenarios, (one, other, spot, scenario) => {
        const together = {
          delta: one.delta + other.delta,
          gamma: one.gamma + other.gamma,
          vega: one.vega + other.vega,
          theta: one.theta + other.theta,
          positionsOnTheChain: 2,
        };
        const apart =
          scenarioProfitAndLossOf(one, spot, scenario).total + scenarioProfitAndLossOf(other, spot, scenario).total;
        const gap = Math.abs(scenarioProfitAndLossOf(together, spot, scenario).total - apart);

        expect(gap).toBeLessThanOrEqual(1e-9 * (1 + spot * spot));
      }),
    );
  });

  it("read back what the browser kept, and stay neutral on anything else", () => {
    fc.assert(
      fc.property(scenarios, fc.string(), (scenario, damaged) => {
        expect(readWhatIfScenario(JSON.stringify(scenario))).toEqual(scenario);
        expect(readWhatIfScenario(`{${damaged}`)).toEqual(neutralScenario);
      }),
    );
  });

  it("only propose a hedge that improves the worst shock to what it announces", () => {
    fc.assert(
      fc.property(greeks, spots, (held, spot) => {
        const shocks = namedShocksOf([]);
        const outcomes = shockOutcomesOf(held, spot, shocks);
        const hedge = shockHedgeOf(outcomes, spot);
        fc.pre(hedge !== null);
        const hedged = shockOutcomesOf({ ...held, delta: held.delta + hedge.underlyingUnits }, spot, shocks);
        const worstBefore = worstOutcomeOf(outcomes)?.profitAndLoss.total ?? 0;
        const worstAfter = worstOutcomeOf(hedged)?.profitAndLoss.total ?? 0;

        expect(worstAfter).toBeGreaterThan(worstBefore);
        expect(Math.abs(worstAfter - hedge.worstTotal)).toBeLessThanOrEqual(1e-9 * (1 + spot * spot));
      }),
    );
  });
});
