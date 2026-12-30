import { readdirSync, readFileSync } from "node:fs";
import { join, relative } from "node:path";
import { describe, expect, it } from "vitest";
import { deskRoot, deskSourceRoots } from "./deskSheets.testkit";

const tokensOfLibraries =
  /^--(radix|tw|ag|color|font|radius|spacing|text|animate|ease|default|container|breakpoint|shadow|blur)-/;

function styleSheetsUnder(directory: string): string[] {
  return readdirSync(directory, { withFileTypes: true }).flatMap((entry) => {
    const path = join(directory, entry.name);
    if (entry.isDirectory()) {
      return styleSheetsUnder(path);
    }
    return entry.name.endsWith(".css") ? [path] : [];
  });
}

const tokensSetByComponents = new Set(["--countdown"]);

const styleSheets = deskSourceRoots.flatMap(styleSheetsUnder).map((path) => ({
  path: relative(deskRoot, path),
  content: readFileSync(path, "utf8"),
}));

function componentFilesUnder(directory: string): string[] {
  return readdirSync(directory, { withFileTypes: true }).flatMap((entry) => {
    const path = join(directory, entry.name);
    if (entry.isDirectory()) {
      return entry.name === "ui" ? [] : componentFilesUnder(path);
    }
    return /\.tsx?$/.test(entry.name) && !/\.test\.tsx?$|testkit/.test(entry.name) ? [path] : [];
  });
}

const componentSources = deskSourceRoots.flatMap(componentFilesUnder).map((path) => ({
  path: relative(deskRoot, path),
  content: readFileSync(path, "utf8"),
}));

const definedTokens = new Set(
  styleSheets.flatMap(({ content }) => [...content.matchAll(/(--[a-z0-9-]+)\s*:/g)].map((match) => match[1])),
);

describe("desk style sheets", () => {
  it("read only tokens the desk defines, so no colour falls back to a literal no theme chose", () => {
    const undefinedReads = styleSheets.flatMap(({ path, content }) =>
      [...content.matchAll(/var\((--[a-z0-9-]+)/g)]
        .map((match) => match[1] ?? "")
        .filter(
          (token) => !definedTokens.has(token) && !tokensSetByComponents.has(token) && !tokensOfLibraries.test(token),
        )
        .map((token) => `${path}: ${token}`),
    );

    expect([...new Set(undefinedReads)]).toEqual([]);
  });

  it("leave the theme to the reader: no component nor rule keeps one for itself", () => {
    const componentsWithATheme = componentSources.filter(({ content }) => /\bdata-theme=/.test(content));
    const rulesWithATheme = styleSheets.filter(({ content }) => /(?<!:root)\[data-theme=[^\]]+\]\s*[,{]/.test(content));

    expect([...componentsWithATheme, ...rulesWithATheme].map(({ path }) => path)).toEqual([]);
  });

  it("never write text in the accent surface, which is a background in every theme", () => {
    const textInAccent = styleSheets
      .filter(({ content }) => /(^|[\s;{])color:\s*var\(--accent[,)]/.test(content))
      .map(({ path }) => path);

    expect(textInAccent).toEqual([]);
  });

  it("write colours as literals only in the palette of primitives, never in a theme, a rule nor a component", () => {
    const colourLiteral = /#[0-9a-fA-F]{3,8}\b|\b(rgba?|hsla?|oklch|oklab|lab|lch|hwb|color)\(/;
    const literalsOutsideThemes = styleSheets.flatMap(({ path, content }) =>
      [...content.matchAll(/([^{}]+)\{([^{}]*)\}/g)]
        .map(([, selector = "", body = ""]) => ({ selector: selectorOf(selector), body }))
        .filter(({ selector, body }) => colourLiteral.test(body) && !isPaletteBlock(selector, body))
        .map(({ selector }) => `${path}: ${selector}`),
    );
    const literalsInComponents = componentSources
      .filter(({ content }) => /["'`](#[0-9a-fA-F]{3,8}|rgba?\(|hsla?\()/.test(content))
      .map(({ path }) => path);

    expect(literalsOutsideThemes).toEqual([]);
    expect(literalsInComponents).toEqual([]);
  });

  it("read a primitive of the palette only where a theme gives its semantic tokens their value", () => {
    const primitivesReadOutsideThemes = styleSheets.flatMap(({ path, content }) =>
      [...content.matchAll(/([^{}]+)\{([^{}]*)\}/g)]
        .map(([, selector = "", body = ""]) => ({ selector: selectorOf(selector), body }))
        .filter(({ selector, body }) => /var\(--palette-/.test(body) && !isThemeBlock(selector, body))
        .map(({ selector }) => `${path}: ${selector}`),
    );
    const primitivesInComponents = componentSources
      .filter(({ content }) => content.includes("--palette-"))
      .map(({ path }) => path);

    expect(primitivesReadOutsideThemes).toEqual([]);
    expect(primitivesInComponents).toEqual([]);
  });

  it("derive the night and day themes from the semantic names of the terminal theme, adding none of their own", () => {
    const themes = themeBlocksOf(desk);
    const terminalNames = new Set(themes[":root"] ?? []);
    const namesOnlyInAThemeOf = (theme: string) => (themes[theme] ?? []).filter((name) => !terminalNames.has(name));

    expect(namesOnlyInAThemeOf(':root[data-theme="night"]')).toEqual([]);
    expect(namesOnlyInAThemeOf(':root[data-theme="day"]')).toEqual([]);
    expect(terminalNames.size).toBeGreaterThan(20);
  });

  it("write every figure in one numeric font, the monospace utility included", () => {
    const fontFamilies = styleSheets.flatMap(({ path, content }) =>
      [...content.matchAll(/(?:^|[\s;{])font-family:\s*([^;}]+)/g)]
        .map((match) => (match[1] ?? "").trim())
        .filter((family) => !["var(--font-numeric)", "var(--font-sans)", "inherit"].includes(family))
        .map((family) => `${path}: ${family}`),
    );

    expect(fontFamilies).toEqual([]);
    expect(desk).toMatch(/--font-mono:\s*var\(--font-numeric\);/);
  });
});

const desk = styleSheets.find(({ path }) => path === "packages/desk-kit/src/styles.css")?.content ?? "";

function themeBlocksOf(content: string): Record<string, string[]> {
  const themes: Record<string, string[]> = {};
  for (const [, selector = "", body = ""] of content.matchAll(/(:root(?:\[data-theme="[a-z]+"\])?) \{([^}]*)\}/g)) {
    const names = [...body.matchAll(/(--[a-z0-9-]+)\s*:\s*([^;]+);/g)]
      .filter(([, , value = ""]) => value.includes("var(--palette-"))
      .map(([, name = ""]) => name);
    if (names.length > 0) {
      themes[selector] = [...(themes[selector] ?? []), ...names];
    }
  }
  return themes;
}

function isPaletteBlock(selector: string, body: string): boolean {
  const declarations = body
    .split(";")
    .map((declaration) => declaration.trim())
    .filter(Boolean);
  return selector === ":root" && declarations.every((declaration) => declaration.startsWith("--palette-"));
}

function selectorOf(prelude: string): string {
  return (prelude.split(";").at(-1) ?? "").replace(/\/\*[\s\S]*?\*\//g, "").trim();
}

function isThemeBlock(selector: string, body: string): boolean {
  const declarations = body
    .split(";")
    .map((declaration) => declaration.trim())
    .filter(Boolean);
  return (
    /^:root(\[data-theme="[a-z]+"\])?$/.test(selector) &&
    declarations.every((declaration) => declaration.startsWith("--") || declaration.startsWith("color-scheme"))
  );
}
