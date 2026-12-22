import { readdirSync, readFileSync } from "node:fs";
import { join, relative } from "node:path";
import { describe, expect, it } from "vitest";
import { systemClock } from "./deskClock";
import { deskKitRoot, deskRoot, deskSourceRoots } from "./deskSheets.testkit";

const clockModule = join(deskKitRoot, "shell", "deskClock.ts");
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
    return /\.test\.(ts|tsx)$/.test(entry.name) && path !== join(deskKitRoot, "shell", "clockReads.test.ts")
      ? [path]
      : [];
  });
}

describe("desk clock", () => {
  it("is read through the desk clock provider only, so tests control time", () => {
    const readers = deskSourceRoots
      .flatMap(productionSourcesUnder)
      .filter((path) => directClockRead.test(readFileSync(path, "utf8")))
      .map((path) => relative(deskRoot, path));

    expect(readers).toEqual([]);
  });

  it("never lets a test wait longer than the default of Testing Library: what a test waits for is driven by it", () => {
    const raisedWait = /\btimeout:\s*[\d_]+/;
    const testsRaisingTheirWait = deskSourceRoots
      .flatMap(testSourcesUnder)
      .filter((path) => raisedWait.test(readFileSync(path, "utf8")))
      .map((path) => relative(deskRoot, path));

    expect(testsRaisingTheirWait).toEqual([]);
  });

  it("tells the system time by default", () => {
    const before = Date.now();
    const now = systemClock.now();

    expect(now).toBeGreaterThanOrEqual(before);
    expect(now).toBeLessThanOrEqual(Date.now());
  });
});
