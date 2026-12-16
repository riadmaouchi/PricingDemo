export function signedValueClassOf(value: number | null): "pnl-gain" | "pnl-loss" | undefined {
  if (value === null || value === 0 || Number.isNaN(value)) {
    return undefined;
  }
  return value > 0 ? "pnl-gain" : "pnl-loss";
}
