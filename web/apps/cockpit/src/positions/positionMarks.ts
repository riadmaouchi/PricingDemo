import { unitsOf } from "@pricing/desk-kit/chains/contractUnits";
import { isStillTrading } from "@pricing/desk-kit/chains/expiryCalendar";
import { measureOf, type TraderBoard } from "@pricing/desk-kit/chains/traderBoard";

export type DeskPosition = {
  optionId: string;
  underlyingSymbol: string;
  expiryDate: string;
  strike: number;
  right: "Call" | "Put";
  netQuantity: number;
  averageOpenPrice: number;
  realizedProfitAndLoss: number;
  tradeCount: number;
  lastTradedAt: string | null;
};

export function deskPositionsPath(underlyingSymbol?: string): string {
  return underlyingSymbol
    ? `/api/positions/?${new URLSearchParams({ underlyingSymbol }).toString()}`
    : "/api/positions/";
}

function heldUnitsOf(position: DeskPosition): number {
  return unitsOf(position.underlyingSymbol, position.netQuantity);
}

export function unrealizedProfitAndLossOf(position: DeskPosition, markPrice: number): number {
  return Number.isFinite(markPrice) ? heldUnitsOf(position) * (markPrice - position.averageOpenPrice) : Number.NaN;
}

export function isExpiredPosition(position: DeskPosition, nowUnixMilliseconds: number): boolean {
  return !isStillTrading(position.underlyingSymbol, position.expiryDate, nowUnixMilliseconds);
}

function rankOf(position: DeskPosition, nowUnixMilliseconds: number): number {
  if (position.netQuantity === 0) {
    return 2;
  }
  return isExpiredPosition(position, nowUnixMilliseconds) ? 1 : 0;
}

export function openPositionsFirst(positions: readonly DeskPosition[], nowUnixMilliseconds: number): DeskPosition[] {
  return [...positions].sort(
    (left, right) =>
      rankOf(left, nowUnixMilliseconds) - rankOf(right, nowUnixMilliseconds) ||
      left.expiryDate.localeCompare(right.expiryDate) ||
      left.underlyingSymbol.localeCompare(right.underlyingSymbol) ||
      left.strike - right.strike,
  );
}

export type DeskGreeks = { delta: number; gamma: number; vega: number; theta: number; positionsOnTheChain: number };

const vegaPerVolatilityPoint = 1 / 100;
const thetaPerDay = 1 / 365;

export function deskGreeksOf(positions: readonly DeskPosition[], board: TraderBoard | null): DeskGreeks {
  const greeks: DeskGreeks = { delta: 0, gamma: 0, vega: 0, theta: 0, positionsOnTheChain: 0 };
  if (!board) {
    return greeks;
  }
  const [delta, gamma, vega, theta] = (["Delta", "Gamma", "Vega", "Theta"] as const).map((measure) =>
    measureOf(board, measure),
  );
  for (const position of positions) {
    const index = board.Composition.OptionIds.indexOf(position.optionId);
    if (index < 0 || position.netQuantity === 0) {
      continue;
    }
    const units = heldUnitsOf(position);
    greeks.positionsOnTheChain += 1;
    greeks.delta += units * (delta?.[index] ?? Number.NaN);
    greeks.gamma += units * (gamma?.[index] ?? Number.NaN);
    greeks.vega += units * (vega?.[index] ?? Number.NaN) * vegaPerVolatilityPoint;
    greeks.theta += units * (theta?.[index] ?? Number.NaN) * thetaPerDay;
  }
  return greeks;
}

export type PositionSections = { open: DeskPosition[]; expired: DeskPosition[]; flat: DeskPosition[] };

export function positionSectionsOf(positions: readonly DeskPosition[], nowUnixMilliseconds: number): PositionSections {
  const ordered = openPositionsFirst(positions, nowUnixMilliseconds);
  return {
    open: ordered.filter((position) => position.netQuantity !== 0 && !isExpiredPosition(position, nowUnixMilliseconds)),
    expired: ordered.filter(
      (position) => position.netQuantity !== 0 && isExpiredPosition(position, nowUnixMilliseconds),
    ),
    flat: ordered.filter((position) => position.netQuantity === 0),
  };
}

export type PositionGroup = { underlyingSymbol: string; expiryDate: string; positions: DeskPosition[] };

export function groupedByChain(positions: readonly DeskPosition[]): PositionGroup[] {
  const groups: PositionGroup[] = [];
  for (const position of positions) {
    const last = groups.at(-1);
    if (last?.underlyingSymbol === position.underlyingSymbol && last.expiryDate === position.expiryDate) {
      last.positions.push(position);
    } else {
      groups.push({
        underlyingSymbol: position.underlyingSymbol,
        expiryDate: position.expiryDate,
        positions: [position],
      });
    }
  }
  return groups;
}

export type PositionMarks = { market: number; theoretical: number; deskFair: number };

function measureAt(board: TraderBoard, measure: Parameters<typeof measureOf>[1], index: number): number {
  return measureOf(board, measure)[index] ?? Number.NaN;
}

export function positionMarksOf(board: TraderBoard | null, optionId: string): PositionMarks {
  const index = board ? board.Composition.OptionIds.indexOf(optionId) : -1;
  if (!board || index < 0) {
    return { market: Number.NaN, theoretical: Number.NaN, deskFair: Number.NaN };
  }
  const bid = measureAt(board, "BidPrice", index);
  const ask = measureAt(board, "AskPrice", index);
  const theoretical = measureAt(board, "TheoreticalValue", index);
  const deskFair = measureAt(board, "DeskFairValue", index);
  return {
    market: bid > 0 && ask > 0 ? (bid + ask) / 2 : Number.NaN,
    theoretical,
    deskFair: Number.isFinite(deskFair) ? deskFair : theoretical,
  };
}

export function marksEffectOf(position: DeskPosition, marks: PositionMarks): number {
  return heldUnitsOf(position) * (marks.deskFair - marks.theoretical);
}

export type ValuationPoint = {
  valuedAt: number;
  spot: number;
  options: Record<string, OptionValuationPoint>;
};

export type OptionValuationPoint = {
  theoretical: number;
  deskFair: number;
  delta: number;
  gamma: number;
  vega: number;
  theta: number;
  modelVolatility: number;
};

export function valuationPointOf(board: TraderBoard): ValuationPoint {
  const options: Record<string, OptionValuationPoint> = {};
  board.Composition.OptionIds.forEach((optionId, index) => {
    const marks = positionMarksOf(board, optionId);
    options[optionId] = {
      theoretical: marks.theoretical,
      deskFair: marks.deskFair,
      delta: measureAt(board, "Delta", index),
      gamma: measureAt(board, "Gamma", index),
      vega: measureAt(board, "Vega", index),
      theta: measureAt(board, "Theta", index),
      modelVolatility: measureAt(board, "ModelVolatility", index),
    };
  });
  return { valuedAt: board.ValuedAtUnixMilliseconds, spot: board.SpotPrice, options };
}

export type ProfitAndLossExplain = {
  delta: number;
  gamma: number;
  vega: number;
  theta: number;
  marks: number;
  unexplained: number;
  total: number;
  positionsExplained: number;
};

const millisecondsPerYear = 365 * 24 * 60 * 60 * 1000;

export function profitAndLossExplainOf(
  positions: readonly DeskPosition[],
  reference: ValuationPoint,
  current: ValuationPoint,
): ProfitAndLossExplain {
  const explain: ProfitAndLossExplain = {
    delta: 0,
    gamma: 0,
    vega: 0,
    theta: 0,
    marks: 0,
    unexplained: 0,
    total: 0,
    positionsExplained: 0,
  };
  const spotMove = current.spot - reference.spot;
  const yearsElapsed = (current.valuedAt - reference.valuedAt) / millisecondsPerYear;
  for (const position of positions) {
    const before = reference.options[position.optionId];
    const after = current.options[position.optionId];
    if (!before || !after || position.netQuantity === 0) {
      continue;
    }
    const units = heldUnitsOf(position);
    const parts = {
      delta: units * before.delta * spotMove,
      gamma: units * 0.5 * before.gamma * spotMove * spotMove,
      vega: units * before.vega * (after.modelVolatility - before.modelVolatility),
      theta: units * before.theta * yearsElapsed,
      marks: units * (after.deskFair - after.theoretical - (before.deskFair - before.theoretical)),
    };
    const total = units * (after.deskFair - before.deskFair);
    if (![...Object.values(parts), total].every(Number.isFinite)) {
      continue;
    }
    explain.delta += parts.delta;
    explain.gamma += parts.gamma;
    explain.vega += parts.vega;
    explain.theta += parts.theta;
    explain.marks += parts.marks;
    explain.total += total;
    explain.unexplained += total - (parts.delta + parts.gamma + parts.vega + parts.theta + parts.marks);
    explain.positionsExplained += 1;
  }
  return explain;
}
