import type { SmilePoint } from "./marketPosition";

export type VolatilityRange = { min: number; max: number };

const margin = 0.15;

export function smileRangeOf(points: readonly SmilePoint[], modelVolatility: number): VolatilityRange | null {
  const curve = points
    .flatMap((point) => [point.mark, point.model])
    .filter((value) => Number.isFinite(value) && value > 0);
  if (Number.isFinite(modelVolatility) && modelVolatility > 0) {
    curve.push(modelVolatility);
  }
  if (curve.length === 0) {
    return null;
  }
  const low = Math.min(...curve);
  const high = Math.max(...curve);
  const padding = Math.max((high - low) * margin, high * 0.05);
  return { min: Math.max(0, low - padding), max: high + padding };
}

export function isClipped(value: number, range: VolatilityRange | null): boolean {
  return range !== null && Number.isFinite(value) && (value < range.min || value > range.max);
}
