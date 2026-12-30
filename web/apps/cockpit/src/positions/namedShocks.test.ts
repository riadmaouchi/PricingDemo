import {
  longestShockName,
  mostSavedShocks,
  type NamedShock,
  namedShocksOf,
  readSavedShocks,
  shockHedgeOf,
  shockOutcomesOf,
  usualShockNames,
  withoutShock,
  withShock,
  worstOutcomeOf,
} from "./namedShocks";
import type { DeskGreeks } from "./positionMarks";
import type { WhatIfScenario } from "./whatIfScenario";

const spot = 60_000;
const greeksOf = (greeks: Partial<DeskGreeks>): DeskGreeks => ({
  delta: 0,
  gamma: 0,
  vega: 0,
  theta: 0,
  positionsOnTheChain: 1,
  ...greeks,
});
const moving = (spotMovePercent: number, volatilityMovePoints = 0): WhatIfScenario => ({
  spotMovePercent,
  volatilityMovePoints,
  daysAhead: 0,
});
const shockOf = (saved: string, scenario: WhatIfScenario): NamedShock => ({ key: saved, saved, scenario });

describe("named shocks", () => {
  it("puts the usual shocks before those the trader saved", () => {
    const shocks = namedShocksOf([{ name: "Election", scenario: moving(-3, 5) }]);

    expect(shocks.map((shock) => shock.usual ?? shock.saved)).toEqual([...usualShockNames, "Election"]);
    expect(new Set(shocks.map((shock) => shock.key)).size).toBe(5);
  });

  it("names the shock that costs the most", () => {
    const outcomes = shockOutcomesOf(greeksOf({ delta: 2 }), spot, namedShocksOf([]));

    expect(worstOutcomeOf(outcomes)?.shock.usual).toBe("crash");
    expect(worstOutcomeOf(outcomes)?.profitAndLoss.total).toBeCloseTo(-24_000);
    expect(worstOutcomeOf([])).toBeNull();
  });

  it("sells the delta of a book that only has delta, which leaves no loss", () => {
    const hedge = shockHedgeOf(shockOutcomesOf(greeksOf({ delta: 2 }), spot, namedShocksOf([])), spot);

    expect(hedge?.underlyingUnits).toBeCloseTo(-2);
    expect(hedge?.worstTotal).toBeCloseTo(0);
  });

  it("balances the two sides of a book short gamma, better than any other quantity", () => {
    const shocks = [shockOf("down", moving(-20)), shockOf("up", moving(10))];
    const outcomes = shockOutcomesOf(greeksOf({ gamma: -0.001 }), spot, shocks);
    const hedge = shockHedgeOf(outcomes, spot);
    const worstWith = (units: number) =>
      Math.min(
        ...outcomes.map(
          ({ shock, profitAndLoss }) => profitAndLoss.total + (units * spot * shock.scenario.spotMovePercent) / 100,
        ),
      );

    expect(hedge?.underlyingUnits).toBeCloseTo(-3);
    expect(hedge?.worstTotal).toBeCloseTo(-36_000);
    for (const units of [-6, -4, -3.1, -2.9, 0, 3]) {
      expect(worstWith(units)).toBeLessThan(hedge?.worstTotal ?? Number.NEGATIVE_INFINITY);
    }
  });

  it("proposes no hedge when the shocks all move the spot one way, when nothing is lost, or when it changes nothing", () => {
    const hedgeOf = (greeks: Partial<DeskGreeks>, moves: readonly WhatIfScenario[]) =>
      shockHedgeOf(
        shockOutcomesOf(
          greeksOf(greeks),
          spot,
          moves.map((move, index) => shockOf(String(index), move)),
        ),
        spot,
      );

    expect(hedgeOf({ delta: 2 }, [moving(-5), moving(-10)])).toBeNull();
    expect(hedgeOf({ delta: -2 }, [moving(5), moving(10)])).toBeNull();
    expect(hedgeOf({ gamma: 0.001 }, [moving(-10), moving(10)])).toBeNull();
    expect(hedgeOf({ vega: 100 }, [moving(-10), moving(10), moving(0, -10)])).toBeNull();
    expect(hedgeOf({ delta: 2 }, [])).toBeNull();
  });

  it("saves a shock under its trimmed name, replaces the same name and forgets one", () => {
    const one = withShock([], "  Election ", moving(-3));
    expect(one).toEqual([{ name: "Election", scenario: moving(-3) }]);
    expect(withShock(one, "Election", moving(4))).toEqual([{ name: "Election", scenario: moving(4) }]);
    expect(withShock(one, "  ", moving(4))).toEqual(one);
    expect(withShock([], "x".repeat(80), moving(1))[0]?.name).toHaveLength(longestShockName);
    expect(withoutShock(one, "Election")).toEqual([]);
    expect(withoutShock(one, "Other")).toEqual(one);
  });

  it("keeps a limited number of shocks, where one of them can still be changed", () => {
    const full = Array.from({ length: mostSavedShocks }, (_, index) => ({
      name: `Shock ${index}`,
      scenario: moving(index),
    }));

    expect(withShock(full, "One more", moving(1))).toEqual(full);
    expect(withShock(full, "Shock 0", moving(9)).at(-1)).toEqual({ name: "Shock 0", scenario: moving(9) });
  });

  it("reads back what was saved and leaves out what it cannot understand", () => {
    const kept = { name: "Election", scenario: moving(-3, 5) };

    expect(readSavedShocks(JSON.stringify([kept]))).toEqual([kept]);
    expect(
      readSavedShocks(
        JSON.stringify([
          null,
          { name: "", scenario: moving(1) },
          { name: 3, scenario: moving(1) },
          { name: "Too far", scenario: moving(90) },
          { name: "Nothing" },
          { name: "Text", scenario: { ...moving(1), daysAhead: "1" } },
          kept,
        ]),
      ),
    ).toEqual([kept]);
    expect(readSavedShocks(null)).toEqual([]);
    expect(readSavedShocks("{}")).toEqual([]);
    expect(readSavedShocks("not json")).toEqual([]);
    expect(readSavedShocks(JSON.stringify(Array.from({ length: 20 }, () => kept)))).toHaveLength(mostSavedShocks);
  });
});
