import { readdirSync, readFileSync } from "node:fs";
import { join, relative } from "node:path";
import { describe, expect, it } from "vitest";
import { deskSourceRoot, deskStyleSheetsUnder } from "./deskSheets.testkit";

const vendoredComponents = join(deskSourceRoot, "components", "ui");
const disabledOpacityClass = /[^\s"'`]*disabled[^\s"'`]*:opacity-\d+/g;
const disabledRule = /([^{}]*:disabled[^{}]*)\{([^}]*)\}/g;

function opacityClassesOfDisabledStates(component: string): string[] {
  return [...component.matchAll(disabledOpacityClass)].map(([found]) => found);
}

function disabledRulesDimmedByOpacity(styleSheet: string): string[] {
  return [...styleSheet.matchAll(disabledRule)]
    .filter(([, , body = ""]) => /(^|[;\s])opacity\s*:/.test(body))
    .map(([, selector = ""]) => selector.trim());
}

describe("disabled states of the desk", () => {
  it("are drawn in the disabled text colour, never faded with an opacity the surface decides the contrast of", () => {
    const fadedComponents = readdirSync(vendoredComponents)
      .filter((name) => name.endsWith(".tsx"))
      .flatMap((name) =>
        opacityClassesOfDisabledStates(readFileSync(join(vendoredComponents, name), "utf8")).map(
          (found) => `${name}: ${found}`,
        ),
      );
    const fadedRules = deskStyleSheetsUnder(deskSourceRoot).flatMap((path) =>
      disabledRulesDimmedByOpacity(readFileSync(path, "utf8")).map(
        (rule) => `${relative(deskSourceRoot, path)}: ${rule}`,
      ),
    );

    expect(fadedComponents).toEqual([]);
    expect(fadedRules).toEqual([]);
  });

  it("finds a disabled state faded by opacity, in a class list or a rule, and leaves other fades alone", () => {
    expect(
      opacityClassesOfDisabledStates(
        '"disabled:opacity-50 data-[disabled=true]:opacity-40 hover:opacity-50 opacity-50"',
      ),
    ).toEqual(["disabled:opacity-50", "data-[disabled=true]:opacity-40"]);
    expect(
      disabledRulesDimmedByOpacity(
        ".a:disabled {\n  opacity: 0.6;\n}\n.b:disabled {\n  color: var(--text-disabled);\n}\n.c {\n  opacity: 0.5;\n}",
      ),
    ).toEqual([".a:disabled"]);
  });
});
