import { unitsOf } from "../chains/contractUnits";
import { measureOf, type TraderBoard } from "../chains/traderBoard";
import type { PayoffLeg } from "./payoff";

export type StrategyGreeks = { delta: number; gamma: number; vegaPerPoint: number; thetaPerDay: number };

export type StrategyMoves = {
  spotMove: number;
  ifSpotRises: number;
  ifSpotFalls: number;
  perVolatilityPoint: number;
  perDay: number;
};

const vegaPerVolatilityPoint = 1 / 100;
const thetaPerDay = 1 / 365;
const spotMoveShare = 1 / 100;

export function strategyGreeksOf(
  legs: readonly PayoffLeg[],
  board: TraderBoard,
  quantity: number,
): StrategyGreeks | null {
  const columns = (["Delta", "Gamma", "Vega", "Theta"] as const).map((measure) => measureOf(board, measure));
  const greeks: StrategyGreeks = { delta: 0, gamma: 0, vegaPerPoint: 0, thetaPerDay: 0 };
  for (const leg of legs) {
    const index = board.Composition.Strikes.findIndex(
      (strike, position) => strike === leg.strike && board.Composition.IsCall[position] === (leg.right === "Call"),
    );
    const values = columns.map((column) => column[index]);
    if (index < 0 || values.some((value) => value === undefined || !Number.isFinite(value))) {
      return null;
    }
    const [legDelta, legGamma, legVega, legTheta] = values as [number, number, number, number];
    const units = (leg.direction === "Buy" ? 1 : -1) * leg.ratio * unitsOf(board.UnderlyingSymbol, quantity);
    greeks.delta += units * legDelta;
    greeks.gamma += units * legGamma;
    greeks.vegaPerPoint += units * legVega * vegaPerVolatilityPoint;
    greeks.thetaPerDay += units * legTheta * thetaPerDay;
  }
  return greeks;
}

export function strategyMovesOf(greeks: StrategyGreeks, spot: number): StrategyMoves {
  const spotMove = spot * spotMoveShare;
  const curvature = 0.5 * greeks.gamma * spotMove * spotMove;
  return {
    spotMove,
    ifSpotRises: greeks.delta * spotMove + curvature,
    ifSpotFalls: -greeks.delta * spotMove + curvature,
    perVolatilityPoint: greeks.vegaPerPoint,
    perDay: greeks.thetaPerDay,
  };
}
