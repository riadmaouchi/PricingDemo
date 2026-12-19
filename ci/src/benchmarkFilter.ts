export function benchmarkFilterOf(classes: readonly string[]): string[] {
  return classes.length === 0 ? ["*"] : classes.map((name) => `*.${name}.*`);
}
