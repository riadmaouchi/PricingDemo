import { readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { deskSourceRoot, deskStyleSheetsUnder } from "./deskSheets.testkit";

const formElements = new Set(["button", "select", "input", "textarea"]);

function outsideLayers(styleSheet: string): string {
  let kept = "";
  let index = 0;
  while (index < styleSheet.length) {
    const layer = styleSheet.indexOf("@layer", index);
    if (layer < 0) {
      return kept + styleSheet.slice(index);
    }
    kept += styleSheet.slice(index, layer);
    const open = styleSheet.indexOf("{", layer);
    const statementEnd = styleSheet.indexOf(";", layer);
    if (open < 0 || (statementEnd >= 0 && statementEnd < open)) {
      index = statementEnd < 0 ? styleSheet.length : statementEnd + 1;
      continue;
    }
    let depth = 0;
    let cursor = open;
    do {
      if (styleSheet[cursor] === "{") {
        depth += 1;
      } else if (styleSheet[cursor] === "}") {
        depth -= 1;
      }
      cursor += 1;
    } while (depth > 0 && cursor < styleSheet.length);
    index = cursor;
  }
  return kept;
}

function unlayeredFormElementColours(styleSheet: string): string[] {
  return [...outsideLayers(styleSheet).matchAll(/([^{}]+)\{([^{}]*)\}/g)]
    .filter(([, selector = "", body = ""]) => {
      const selectors = selector.split(",").map((part) => part.trim());
      return selectors.some((part) => formElements.has(part)) && /(^|[;\s])color\s*:/.test(body);
    })
    .map(([, selector = ""]) => selector.trim());
}

describe("cascade layers of the desk", () => {
  it("keep the resets of form elements in the base layer, so a utility colour of a component always wins", () => {
    const offenders = deskStyleSheetsUnder(deskSourceRoot).flatMap((path) =>
      unlayeredFormElementColours(readFileSync(path, "utf8")).map(
        (selector) => `${path.slice(deskSourceRoot.length + 1)}: ${selector}`,
      ),
    );

    expect(offenders).toEqual([]);
    expect(readFileSync(join(deskSourceRoot, "styles.css"), "utf8")).toMatch(
      /@layer base \{[\s\S]*?button,\s*select,\s*input \{\s*font: inherit;\s*color: inherit;/,
    );
  });

  it("finds a form element coloured outside any layer, and lets layered rules and classes through", () => {
    const sheet = [
      "@layer base { button { color: inherit; } }",
      "@layer theme, base;",
      "button,\nselect { color: inherit; }",
      ".primary-button { color: black; }",
      "input { font: inherit; }",
    ].join("\n");

    expect(unlayeredFormElementColours(sheet)).toEqual(["button,\nselect"]);
  });
});
