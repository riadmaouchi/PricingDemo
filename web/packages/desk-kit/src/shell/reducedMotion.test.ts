import { readdirSync, readFileSync } from "node:fs";
import { join, relative } from "node:path";
import { describe, expect, it } from "vitest";
import { deskRoot, deskSourceRoots } from "./deskSheets.testkit";

const motionDeclaration = /^\s*(animation|transition)(-[a-z-]+)?\s*:\s*([^;]*);/;
const motionAllowed = "@media (prefers-reduced-motion: no-preference)";

function styleSheetsUnder(directory: string): string[] {
  return readdirSync(directory, { withFileTypes: true }).flatMap((entry) => {
    const path = join(directory, entry.name);
    if (entry.isDirectory()) {
      return entry.name === "ui" ? [] : styleSheetsUnder(path);
    }
    return entry.name.endsWith(".css") ? [path] : [];
  });
}

function motionOutsideNoPreference(styleSheet: string): string[] {
  const openBlocks: string[] = [];
  const found: string[] = [];
  let header = "";
  for (const line of styleSheet.split("\n")) {
    const declaration = motionDeclaration.exec(line);
    if (declaration && declaration[3]?.trim() !== "none" && !openBlocks.includes(motionAllowed)) {
      found.push(line.trim());
    }
    for (const character of line) {
      if (character === "{") {
        openBlocks.push(header.trim());
        header = "";
      } else if (character === "}") {
        openBlocks.pop();
        header = "";
      } else if (character === ";") {
        header = "";
      } else {
        header += character;
      }
    }
    header += " ";
  }
  return found;
}

describe("motion of the desk", () => {
  it("moves only for a reader who did not ask for less motion", () => {
    const moving = deskSourceRoots
      .flatMap(styleSheetsUnder)
      .flatMap((path) =>
        motionOutsideNoPreference(readFileSync(path, "utf8")).map((line) => `${relative(deskRoot, path)}: ${line}`),
      );

    expect(moving).toEqual([]);
  });

  it("finds a motion declared outside the no-preference block, and only there", () => {
    const sheet = [
      ".spinner {",
      "  animation: spin 1s linear infinite;",
      "}",
      "@media (prefers-reduced-motion: no-preference) {",
      "  .fade {",
      "    transition: opacity 0.2s;",
      "  }",
      "}",
      ".still {",
      "  transition: none;",
      "}",
    ].join("\n");

    expect(motionOutsideNoPreference(sheet)).toEqual(["animation: spin 1s linear infinite;"]);
  });
});
