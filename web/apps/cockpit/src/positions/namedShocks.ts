import type { DeskGreeks } from "./positionMarks";
import {
  isWithinBounds,
  type ScenarioProfitAndLoss,
  scenarioProfitAndLossOf,
  type WhatIfScenario,
} from "./whatIfScenario";

export const usualShockNames = ["crash", "sellOff", "rally", "volatilityCrush"] as const;

export type UsualShockName = (typeof usualShockNames)[number];

export type SavedShock = { name: string; scenario: WhatIfScenario };

export type NamedShock = { key: string; scenario: WhatIfScenario } & (
  | { usual: UsualShockName; saved?: never }
  | { saved: string; usual?: never }
);

export type ShockOutcome = { shock: NamedShock; profitAndLoss: ScenarioProfitAndLoss };

export type ShockHedge = { underlyingUnits: number; worstTotal: number };

export const savedShocksKey = "pricing-desk.saved-shocks";

export const mostSavedShocks = 12;

export const longestShockName = 40;

const worthwhileImprovement = 0.01;

const usualScenarios: Record<UsualShockName, WhatIfScenario> = {
  crash: { spotMovePercent: -20, volatilityMovePoints: 20, daysAhead: 0 },
  sellOff: { spotMovePercent: -10, volatilityMovePoints: 8, daysAhead: 0 },
  rally: { spotMovePercent: 10, volatilityMovePoints: 3, daysAhead: 0 },
  volatilityCrush: { spotMovePercent: 0, volatilityMovePoints: -10, daysAhead: 0 },
};

export function namedShocksOf(saved: readonly SavedShock[]): NamedShock[] {
  return [
    ...usualShockNames.map((usual) => ({ key: `usual ${usual}`, usual, scenario: usualScenarios[usual] })),
    ...saved.map(({ name, scenario }) => ({ key: `saved ${name}`, saved: name, scenario })),
  ];
}

export function shockOutcomesOf(greeks: DeskGreeks, spot: number, shocks: readonly NamedShock[]): ShockOutcome[] {
  return shocks.map((shock) => ({ shock, profitAndLoss: scenarioProfitAndLossOf(greeks, spot, shock.scenario) }));
}

export function worstOutcomeOf(outcomes: readonly ShockOutcome[]): ShockOutcome | null {
  return outcomes.reduce<ShockOutcome | null>(
    (worst, outcome) => (worst === null || outcome.profitAndLoss.total < worst.profitAndLoss.total ? outcome : worst),
    null,
  );
}

export function shockHedgeOf(outcomes: readonly ShockOutcome[], spot: number): ShockHedge | null {
  const lines = outcomes.map(({ shock, profitAndLoss }) => ({
    total: profitAndLoss.total,
    perUnit: (spot * shock.scenario.spotMovePercent) / 100,
  }));
  if (!lines.some((line) => line.perUnit < 0) || !lines.some((line) => line.perUnit > 0)) {
    return null;
  }
  const worstWith = (units: number) => Math.min(...lines.map((line) => line.total + units * line.perUnit));
  const unhedged = worstWith(0);
  const crossings = lines.flatMap((line, index) =>
    lines
      .slice(index + 1)
      .filter((other) => other.perUnit !== line.perUnit)
      .map((other) => (other.total - line.total) / (line.perUnit - other.perUnit)),
  );
  const best = crossings
    .map((underlyingUnits) => ({ underlyingUnits, worstTotal: worstWith(underlyingUnits) }))
    .reduce<ShockHedge>(
      (held, hedge) =>
        hedge.worstTotal > held.worstTotal ||
        (hedge.worstTotal === held.worstTotal && Math.abs(hedge.underlyingUnits) < Math.abs(held.underlyingUnits))
          ? hedge
          : held,
      { underlyingUnits: 0, worstTotal: unhedged },
    );
  return unhedged < 0 && best.worstTotal - unhedged > -unhedged * worthwhileImprovement ? best : null;
}

export function withShock(saved: readonly SavedShock[], name: string, scenario: WhatIfScenario): SavedShock[] {
  const trimmed = name.trim().slice(0, longestShockName);
  if (trimmed === "") {
    return [...saved];
  }
  const others = saved.filter((shock) => shock.name !== trimmed);
  return others.length >= mostSavedShocks ? [...saved] : [...others, { name: trimmed, scenario }];
}

export function withoutShock(saved: readonly SavedShock[], name: string): SavedShock[] {
  return saved.filter((shock) => shock.name !== name);
}

const isScenario = (value: unknown): value is WhatIfScenario => {
  const scenario = value as Partial<Record<keyof WhatIfScenario, unknown>> | null | undefined;
  return (["spotMovePercent", "volatilityMovePoints", "daysAhead"] as const).every((field) => {
    const move = scenario?.[field];
    return typeof move === "number" && isWithinBounds(field, move);
  });
};

export function readSavedShocks(stored: string | null): SavedShock[] {
  try {
    const parsed: unknown = JSON.parse(stored ?? "[]");
    return Array.isArray(parsed)
      ? parsed
          .filter(
            (shock: Partial<SavedShock> | null): shock is SavedShock =>
              typeof shock?.name === "string" && shock.name.trim() !== "" && isScenario(shock.scenario),
          )
          .slice(0, mostSavedShocks)
      : [];
  } catch {
    return [];
  }
}
