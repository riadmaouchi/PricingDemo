import { readFileSync } from "node:fs";
import { describe, expect, it } from "vitest";
import { deskStyleSheets } from "./deskSheets.testkit";

const innermostRule = /([^{};]+)\{([^{}]*)\}/g;
const opacity = /(?:^|[;\s])opacity:\s*([\d.]+)/;
const stepOfAnAnimation = /^(from|to|[\d.]+%)$/;
const fadedWithoutTextToRead = [".desk-explain-part--total .desk-explain-bar", ".smile-chart .u-legend .u-off"];

function fadedRulesOf(styleSheet: string): string[] {
  return [...styleSheet.matchAll(innermostRule)].flatMap(([, selector = "", declarations = ""]) => {
    const amount = Number(opacity.exec(declarations)?.[1] ?? 1);
    const isAStep = selector.split(",").every((part) => stepOfAnAnimation.test(part.trim()));
    return amount > 0 && amount < 1 && !isAStep ? [selector.trim()] : [];
  });
}

describe("text of the desk", () => {
  it("is never faded, which takes it below the contrast its colour was chosen for", () => {
    const faded = deskStyleSheets().flatMap((path) => fadedRulesOf(readFileSync(path, "utf8")));

    expect(faded.toSorted((left, right) => left.localeCompare(right))).toEqual(fadedWithoutTextToRead);
  });

  it("finds a faded rule, and lets hidden, whole and animated ones through", () => {
    const sheet = [
      ".hint { color: var(--text); opacity: 0.7; }",
      ".hidden { opacity: 0; }",
      ".whole { opacity: 1; }",
      "@media print { .printed { opacity: .5; } }",
      "@keyframes pulse { from, 50% { opacity: 0.5; } }",
    ].join("\n");

    expect(fadedRulesOf(sheet)).toEqual([".hint", ".printed"]);
  });
});
