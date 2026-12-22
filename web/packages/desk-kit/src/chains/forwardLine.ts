export function strikeBelowTheForwardLine(strikes: readonly number[], forward: number): number | null {
  if (!Number.isFinite(forward)) {
    return null;
  }
  const above = strikes.filter((strike) => strike >= forward);
  const below = strikes.filter((strike) => strike < forward);
  if (above.length === 0 || below.length === 0) {
    return null;
  }
  return Math.min(...above);
}
