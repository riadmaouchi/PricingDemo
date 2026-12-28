export type UnderlyingResult = {
  underlyingSymbol: string;
  result: number | null;
  optionsMeasured: number;
  optionsNotMeasured: number;
};

export type DeskResult = { amount: number | null; optionsMeasured: number; options: number };

export function deskResultBetweenPath(start: number, end: number): string {
  const period = new URLSearchParams({ from: new Date(start).toISOString(), to: new Date(end).toISOString() });
  return `/api/positions/result?${period.toString()}`;
}

export function deskResultOf(underlyings: readonly UnderlyingResult[]): DeskResult {
  const measured = underlyings.reduce((total, underlying) => total + underlying.optionsMeasured, 0);
  const options = underlyings.reduce((total, underlying) => total + underlying.optionsNotMeasured, measured);
  const amount = underlyings.reduce((total, underlying) => total + (underlying.result ?? 0), 0);
  return { amount: measured === 0 && options > 0 ? null : amount, optionsMeasured: measured, options };
}
