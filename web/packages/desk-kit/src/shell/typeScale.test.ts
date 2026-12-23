import { readdirSync, readFileSync } from "node:fs";
import { join, relative } from "node:path";
import { describe, expect, it } from "vitest";
import { deskRoot, deskSourceRoots } from "./deskSheets.testkit";

const scaleInPixels = { "2xs": 11, xs: 12, sm: 13, md: 14, lg: 16, xl: 20, "2xl": 24, "3xl": 28 };

function styleSheetsUnder(directory: string): string[] {
  return readdirSync(directory, { withFileTypes: true }).flatMap((entry) => {
    const path = join(directory, entry.name);
    if (entry.isDirectory()) {
      return styleSheetsUnder(path);
    }
    return entry.name.endsWith(".css") ? [path] : [];
  });
}

const styleSheets = deskSourceRoots.flatMap(styleSheetsUnder).map((path) => ({
  path: relative(deskRoot, path),
  content: readFileSync(path, "utf8"),
}));

describe("type scale of the desk", () => {
  it("is eight steps from 11 to 28 pixels, in rem so the reader's zoom applies", () => {
    const deskStyles = styleSheets.find(({ path }) => path === "packages/desk-kit/src/styles.css")?.content ?? "";
    const steps = Object.fromEntries(
      [...deskStyles.matchAll(/--type-([a-z0-9]+):\s*([0-9.]+)rem/g)].map((match) => [match[1], Number(match[2]) * 16]),
    );

    expect(steps).toEqual(scaleInPixels);
  });

  it("is the only source of font sizes: a style sheet names a step or stays relative to its parent", () => {
    const sizesOffTheScale = styleSheets.flatMap(({ path, content }) =>
      [...content.matchAll(/font-size:\s*([^;]+);/g)]
        .map((match) => (match[1] ?? "").trim())
        .filter(
          (size) =>
            !/^var\(--type-(2xs|xs|sm|md|lg|xl|2xl|3xl)\)$/.test(size) && !/^([0-9.]+em|inherit|[0-9.]+%)$/.test(size),
        )
        .map((size) => `${path}: ${size}`),
    );

    expect(sizesOffTheScale).toEqual([]);
  });
});
