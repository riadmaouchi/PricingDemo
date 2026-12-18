import { readdirSync, readFileSync } from "node:fs";
import { join, relative } from "node:path";
import { describe, expect, it } from "vitest";
import { systemClock } from "./deskClock";

const sourceRoot = join(process.cwd(), "src");
const clockModule = join(sourceRoot, "shell", "deskClock.ts");
const directClockRead = /\bDate\.now\(|\bnew Date\(\)|\bperformance\.now\(/;

function productionSourcesUnder(directory: string): string[] {
  return readdirSync(directory, { withFileTypes: true }).flatMap((entry) => {
    const path = join(directory, entry.name);
    if (entry.isDirectory()) {
      return productionSourcesUnder(path);
    }
    const isSource = /\.(ts|tsx)$/.test(entry.name);
    const isTestCode = /\.test\.(ts|tsx)$|\.testkit\.ts$|testSetup\.ts$/.test(entry.name);
    return isSource && !isTestCode && path !== clockModule ? [path] : [];
  });
}

function testSourcesUnder(directory: string): string[] {
  return readdirSync(directory, { withFileTypes: true }).flatMap((entry) => {
    const path = join(directory, entry.name);
    if (entry.isDirectory()) {
      return testSourcesUnder(path);
    }
    return /\.test\.(ts|tsx)$/.test(entry.name) && path !== join(sourceRoot, "shell", "clockReads.test.ts")
      ? [path]
      : [];
  });
}

describe("desk clock", () => {
  it("is read through the desk clock provider only, so tests control time", () => {
    const readers = productionSourcesUnder(sourceRoot)
      .filter((path) => directClockRead.test(readFileSync(path, "utf8")))
      .map((path) => relative(sourceRoot, path));

    expect(readers).toEqual([]);
  });

  it("never lets a test wait longer than the default of Testing Library: what a test waits for is driven by it", () => {
    const raisedWait = /\btimeout:\s*[\d_]+/;
    const testsRaisingTheirWait = testSourcesUnder(sourceRoot)
      .filter((path) => raisedWait.test(readFileSync(path, "utf8")))
      .map((path) => relative(sourceRoot, path));

    expect(testsRaisingTheirWait).toEqual([]);
  });

  it("tells the system time by default", () => {
    const before = Date.now();
    const now = systemClock.now();

    expect(now).toBeGreaterThanOrEqual(before);
    expect(now).toBeLessThanOrEqual(Date.now());
  });
});
