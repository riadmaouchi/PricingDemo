export async function inPool<Item, Result>(items: readonly Item[], width: number, run: (item: Item) => Promise<Result>): Promise<Result[]> {
  const results: Result[] = new Array(items.length);
  let next = 0;
  const worker = async () => {
    while (next < items.length) {
      const index = next++;
      results[index] = await run(items[index]);
    }
  };
  await Promise.all(Array.from({ length: Math.min(width, items.length) }, worker));
  return results;
}

export function discoveredTests(listing: string, testNamespace: string): string[] {
  return listing
    .split("\n")
    .map((line) => line.trim())
    .filter((line) => line.startsWith(`${testNamespace}.`) && /^[\w.]+$/.test(line));
}

export function testCountOf(summary: string): number {
  const total = summary
    .split("\n")
    .map((line) => line.replaceAll(" ", "").trim())
    .find((line) => /^total:\d+$/.test(line));
  return total ? Number(total.slice("total:".length)) : 0;
}
