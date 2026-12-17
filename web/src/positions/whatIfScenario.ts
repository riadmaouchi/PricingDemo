import type { DeskGreeks } from "./positionMarks";

export type WhatIfScenario = { spotMovePercent: number; volatilityMovePoints: number; daysAhead: number };

export type ScenarioProfitAndLoss = { delta: number; gamma: number; vega: number; theta: number; total: number };

export const neutralScenario: WhatIfScenario = { spotMovePercent: 0, volatilityMovePoints: 0, daysAhead: 0 };

export const whatIfScenarioStorageKey = "pricing-desk.what-if-scenario";

export const gridSpotMovesInPercent = [-10, -5, -2, 0, 2, 5, 10] as const;

export const gridVolatilityMovesInPoints = [-5, 0, 5] as const;

const bounds: Record<keyof WhatIfScenario, readonly [number, number]> = {
  spotMovePercent: [-50, 50],
  volatilityMovePoints: [-30, 30],
  daysAhead: [0, 365],
};

export function isWithinBounds(field: keyof WhatIfScenario, value: number): boolean {
  const [lowest, highest] = bounds[field];
  return Number.isFinite(value) && value >= lowest && value <= highest;
}

export function scenarioProfitAndLossOf(
  greeks: DeskGreeks,
  spot: number,
  scenario: WhatIfScenario,
): ScenarioProfitAndLoss {
  const spotMove = (spot * scenario.spotMovePercent) / 100;
  const parts = {
    delta: greeks.delta * spotMove,
    gamma: 0.5 * greeks.gamma * spotMove * spotMove,
    vega: greeks.vega * scenario.volatilityMovePoints,
    theta: greeks.theta * scenario.daysAhead,
  };
  return { ...parts, total: parts.delta + parts.gamma + parts.vega + parts.theta };
}

export function scenarioGridOf(greeks: DeskGreeks, spot: number, daysAhead: number): number[][] {
  return gridVolatilityMovesInPoints.map((volatilityMovePoints) =>
    gridSpotMovesInPercent.map(
      (spotMovePercent) =>
        scenarioProfitAndLossOf(greeks, spot, { spotMovePercent, volatilityMovePoints, daysAhead }).total,
    ),
  );
}

export function readWhatIfScenario(stored: string | null): WhatIfScenario {
  try {
    const parsed = JSON.parse(stored ?? "null") as Partial<Record<keyof WhatIfScenario, unknown>> | null;
    const fieldOf = (field: keyof WhatIfScenario) => {
      const value = parsed?.[field];
      return typeof value === "number" && isWithinBounds(field, value) ? value : neutralScenario[field];
    };
    return {
      spotMovePercent: fieldOf("spotMovePercent"),
      volatilityMovePoints: fieldOf("volatilityMovePoints"),
      daysAhead: fieldOf("daysAhead"),
    };
  } catch {
    return neutralScenario;
  }
}
