import { readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { deskKitRoot } from "./deskSheets.testkit";

const stylesheet = readFileSync(join(deskKitRoot, "styles.css"), "utf8");

function declarationsOf(block: string): [string, string][] {
  return [...block.matchAll(/--([a-z0-9-]+):\s*([^;]+);/g)].map(([, name = "", value = ""]) => [name, value.trim()]);
}

const themeBlocks = [...stylesheet.matchAll(/(:root(?:\[data-theme="[a-z]+"\])?) \{([^}]*)\}/g)].map(
  ([, selector = "", body = ""]) => ({ selector, declarations: declarationsOf(body) }),
);
const palette = Object.fromEntries(
  themeBlocks.flatMap(({ declarations }) => declarations.filter(([name]) => name.startsWith("palette-"))),
);

function resolved(value: string): string {
  return value.replace(/var\(--(palette-[a-z0-9-]+)\)/g, (_, primitive: string) => palette[primitive] ?? "");
}

function tokensOf(selector: string): Record<string, string> {
  const block = themeBlocks.find(
    (candidate) => candidate.selector === selector && candidate.declarations.some(([name]) => name === "surface-1"),
  );
  return Object.fromEntries(
    (block?.declarations ?? [])
      .map(([name, value]) => [name, resolved(value)])
      .filter(([, value]) => /^(#[0-9a-f]{6}|rgba\([^)]+\))$/.test(value ?? "")),
  );
}

function hexOf(channels: number[]) {
  return `#${channels.map((channel) => Math.round(channel).toString(16).padStart(2, "0")).join("")}`;
}

function laidOver(tint: string, surface: string) {
  const [red = 0, green = 0, blue = 0, alpha = 1] = (/rgba\(([^)]+)\)/.exec(tint)?.[1] ?? "").split(",").map(Number);
  const below = [1, 3, 5].map((offset) => Number.parseInt(surface.slice(offset, offset + 2), 16));
  return hexOf([red, green, blue].map((channel, index) => channel * alpha + (below[index] ?? 0) * (1 - alpha)));
}

const terminal = tokensOf(":root");
const themes = {
  terminal,
  night: { ...terminal, ...tokensOf(':root[data-theme="night"]') },
  day: { ...terminal, ...tokensOf(':root[data-theme="day"]') },
};

function relativeLuminance(color: string) {
  const [red = 0, green = 0, blue = 0] = [1, 3, 5].map((offset) => {
    const channel = Number.parseInt(color.slice(offset, offset + 2), 16) / 255;
    return channel <= 0.03928 ? channel / 12.92 : ((channel + 0.055) / 1.055) ** 2.4;
  });
  return 0.2126 * red + 0.7152 * green + 0.0722 * blue;
}

function contrastOf(foreground: string, background: string) {
  const [lighter, darker] = [relativeLuminance(foreground), relativeLuminance(background)].sort(
    (left, right) => right - left,
  );
  return ((lighter ?? 0) + 0.05) / ((darker ?? 0) + 0.05);
}

const panelSurfaces = ["surface-0", "surface-1", "surface-2"];
const everySurface = [...panelSurfaces, "surface-3"];
const tintedRows = [
  "brand-soft",
  "positive-soft",
  "negative-soft",
  "warning-soft",
  "at-the-money",
  "in-the-money",
  "value-flash",
];
const gridCellTints = ["in-the-money", "at-the-money", "value-flash"];
const textOnTintedRows = ["text", "text-muted", "text-subtle", "brand-ink", "positive", "negative", "warning"];
const inkOfTints: Record<string, string> = {
  "brand-soft": "brand-ink",
  "positive-soft": "positive",
  "negative-soft": "negative",
  "warning-soft": "warning",
};
const readableText: [string, string[]][] = [
  ["text", everySurface],
  ["text-muted", everySurface],
  ["text-subtle", everySurface],
  ["brand-ink", everySurface],
  ["positive", everySurface],
  ["negative", everySurface],
  ["warning", everySurface],
  ["calls", everySurface],
  ["puts", everySurface],
];
const disabledText: [string, string[]] = ["text-disabled", everySurface];
const disabledContrast = 3;

function textsOn(row: string, tint: string): string[] {
  if (row === "surface-1" || row === "selected row") {
    return textOnTintedRows;
  }
  const ink = inkOfTints[tint];
  return ink === undefined ? ["text"] : ["text", ink];
}

describe("desk themes", () => {
  for (const [theme, tokens] of Object.entries(themes)) {
    it(`keep every text of the ${theme} theme at the WCAG AA contrast of 4.5:1 on every surface, tint and selected row it is written on and on the brand, and disabled text at 3:1, dimmer than any text`, () => {
      const belowAa = readableText.flatMap(([text, surfaces]) =>
        surfaces
          .map((surface) => ({
            pair: `${text} on ${surface}`,
            ratio: contrastOf(tokens[text] ?? "", tokens[surface] ?? ""),
          }))
          .filter(({ ratio }) => !(ratio >= 4.5))
          .map(({ pair, ratio }) => `${pair} ${ratio.toFixed(2)}`),
      );
      const onBrand = contrastOf(tokens["brand-contrast"] ?? "", tokens.brand ?? "");
      const rowBackgrounds = {
        "surface-0": tokens["surface-0"] ?? "",
        "surface-1": tokens["surface-1"] ?? "",
        "surface-2": tokens["surface-2"] ?? "",
        "selected row": laidOver(tokens["brand-soft"] ?? "", tokens["surface-1"] ?? ""),
      };
      const belowAaOnTints = Object.entries(rowBackgrounds).flatMap(([row, rowBackground]) =>
        (row === "selected row" ? gridCellTints : tintedRows).flatMap((tint) =>
          textsOn(row, tint)
            .map((text) => ({
              pair: `${text} on ${tint} over ${row}`,
              ratio: contrastOf(tokens[text] ?? "", laidOver(tokens[tint] ?? "", rowBackground)),
            }))
            .filter(({ ratio }) => !(ratio >= 4.5))
            .map(({ pair, ratio }) => `${pair} ${ratio.toFixed(2)}`),
        ),
      );

      const [disabled, disabledSurfaces] = disabledText;
      const disabledBelowThree = disabledSurfaces
        .map((surface) => ({ surface, ratio: contrastOf(tokens[disabled] ?? "", tokens[surface] ?? "") }))
        .filter(({ ratio }) => !(ratio >= disabledContrast))
        .map(({ surface, ratio }) => `${disabled} on ${surface} ${ratio.toFixed(2)}`);
      const disabledFromText =
        contrastOf(tokens[disabled] ?? "", tokens["surface-1"] ?? "") <
        contrastOf(tokens["text-subtle"] ?? "", tokens["surface-1"] ?? "");

      expect(belowAa).toEqual([]);
      expect(disabledBelowThree).toEqual([]);
      expect(disabledFromText).toBe(true);
      expect(belowAaOnTints).toEqual([]);
      expect(onBrand).toBeGreaterThanOrEqual(4.5);
    });
  }

  it("read the three themes from the stylesheet", () => {
    expect(Object.values(themes).map((tokens) => tokens["surface-1"])).toEqual(["#161a1e", "#0b1220", "#ffffff"]);
    expect(contrastOf("#ffffff", "#000000")).toBeCloseTo(21, 5);
    expect(contrastOf("#777777", "#ffffff")).toBeCloseTo(4.48, 2);
    expect(laidOver("rgba(255, 255, 255, 0.5)", "#000000")).toBe("#808080");
  });
});
