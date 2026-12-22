import { readdirSync, readFileSync } from "node:fs";
import { join, relative } from "node:path";
import { describe, expect, it } from "vitest";

const sourceRoot = join(process.cwd(), "src");
const spacingProperty =
  /^\s*(padding|margin|gap|row-gap|column-gap|padding-[a-z-]+|margin-[a-z-]+|inset[a-z-]*|top|left|right|bottom)\s*:\s*([^;]+);/;
const length = /(?<![\w.])(-?\d*\.?\d+)(rem|px)\b/g;
const hairlines = new Set([1, 2]);

function styleSheetsUnder(directory: string): string[] {
  return readdirSync(directory, { withFileTypes: true }).flatMap((entry) => {
    const path = join(directory, entry.name);
    if (entry.isDirectory()) {
      return entry.name === "ui" ? [] : styleSheetsUnder(path);
    }
    return entry.name.endsWith(".css") ? [path] : [];
  });
}

function pixelsOf(value: string, unit: string): number {
  return Math.abs(Number(value)) * (unit === "rem" ? 16 : 1);
}

function spacingOffTheGrid(styleSheet: string): string[] {
  return styleSheet.split("\n").flatMap((line) => {
    const declaration = spacingProperty.exec(line);
    if (!declaration) {
      return [];
    }
    return [...(declaration[2] ?? "").matchAll(length)]
      .filter(([, value = "0", unit = "px"]) => {
        const pixels = pixelsOf(value, unit);
        return pixels % 4 !== 0 && !hairlines.has(pixels);
      })
      .map(() => line.trim());
  });
}

describe("spacing of the desk", () => {
  it("sits on a 4 px grid, hairlines of 1 and 2 px aside, in every desk sheet", () => {
    const offTheGrid = styleSheetsUnder(sourceRoot).flatMap((path) =>
      spacingOffTheGrid(readFileSync(path, "utf8")).map((line) => `${relative(sourceRoot, path)}: ${line}`),
    );

    expect(offTheGrid).toEqual([]);
  });

  it("finds a spacing off the grid and lets the grid and hairlines through", () => {
    const sheet = [
      ".a { padding: 0.35rem 0.5rem; }",
      ".b {",
      "  gap: 0.75rem;",
      "  margin-top: 1px;",
      "  inset-inline: 6px;",
      "  width: 0.35rem;",
      "}",
    ].join("\n");

    expect(spacingOffTheGrid(sheet)).toEqual(["inset-inline: 6px;"]);
  });
});
