import { readFileSync } from "node:fs";
import { relative } from "node:path";
import { describe, expect, it } from "vitest";
import { deskSourceRoot, deskStyleSheetsUnder } from "./deskSheets.testkit";

const radiusDeclaration = /^\s*(border-radius|border-[a-z-]+-radius)\s*:\s*([^;]+);/;
const shadowDeclaration = /^\s*box-shadow\s*:\s*([^;]+);/;
const radiusToken = /^var\(--radius(-[a-z]+)?\)$/;
const elevationToken = /^var\(--shadow(-[a-z]+)?\)$/;
const ring = /^(inset )?0 0 0 \d+px /;
const edgeBar = /^inset -?\d+px 0 0 /;

function isRadiusOnTheScale(value: string): boolean {
  return value.split(/\s+/).every((part) => part === "0" || part === "50%" || radiusToken.test(part));
}

function isElevationOrMark(value: string): boolean {
  return value === "none" || elevationToken.test(value) || ring.test(value) || edgeBar.test(value);
}

function shapesOffTheScale(styleSheet: string): string[] {
  return styleSheet.split("\n").flatMap((line) => {
    const radius = radiusDeclaration.exec(line);
    if (radius && !isRadiusOnTheScale((radius[2] ?? "").trim())) {
      return [line.trim()];
    }
    const shadow = shadowDeclaration.exec(line);
    if (shadow && !isElevationOrMark((shadow[1] ?? "").trim())) {
      return [line.trim()];
    }
    return [];
  });
}

describe("shapes of the desk", () => {
  it("round corners and raise surfaces only through the radius and elevation tokens", () => {
    const offTheScale = deskStyleSheetsUnder(deskSourceRoot).flatMap((path) =>
      shapesOffTheScale(readFileSync(path, "utf8")).map((line) => `${relative(deskSourceRoot, path)}: ${line}`),
    );

    expect(offTheScale).toEqual([]);
  });

  it("finds a literal radius or shadow and lets tokens, circles, rings and edge bars through", () => {
    const sheet = [
      ".a {",
      "  border-radius: var(--radius-pill);",
      "  border-top-left-radius: 0;",
      "  border-radius: 50%;",
      "  border-radius: var(--radius-sheet) var(--radius-sheet) 0 0;",
      "  border-radius: 5px;",
      "  box-shadow: var(--shadow-raised);",
      "  box-shadow: 0 0 0 2px var(--surface-1);",
      "  box-shadow: inset 3px 0 0 var(--positive);",
      "  box-shadow: 0 2px 6px black;",
      "}",
    ].join("\n");

    expect(shapesOffTheScale(sheet)).toEqual(["border-radius: 5px;", "box-shadow: 0 2px 6px black;"]);
  });
});
