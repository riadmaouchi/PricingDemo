const units: readonly [Intl.RelativeTimeFormatUnit, number][] = [
  ["day", 86_400_000],
  ["hour", 3_600_000],
  ["minute", 60_000],
  ["second", 1_000],
];

export function relativeTimeOf(at: number, now: number, format: Intl.RelativeTimeFormat): string {
  const elapsed = at - now;
  const [unit, length] = units.find(([, unitLength]) => Math.abs(elapsed) >= unitLength) ?? ["second", 1_000];
  return format.format(Math.trunc(elapsed / length), unit);
}
