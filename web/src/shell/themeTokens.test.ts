import { readdirSync, readFileSync } from "node:fs";
import { join, relative } from "node:path";
import { describe, expect, it } from "vitest";

const sourceRoot = join(process.cwd(), "src");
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

const styleSheets = styleSheetsUnder(sourceRoot).map((path) => ({
  path: relative(sourceRoot, path),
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

  it("never write text in the accent surface, which is a background in every theme", () => {
    const textInAccent = styleSheets
      .filter(({ content }) => /(^|[\s;{])color:\s*var\(--accent[,)]/.test(content))
      .map(({ path }) => path);

    expect(textInAccent).toEqual([]);
  });
});
