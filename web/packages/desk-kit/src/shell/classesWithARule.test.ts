import { readdirSync, readFileSync } from "node:fs";
import { createRequire } from "node:module";
import { join, relative } from "node:path";
import { compile } from "tailwindcss";
import { beforeAll, describe, expect, it } from "vitest";
import { deskRoot, deskSourceRoots, deskStyleSheets } from "./deskSheets.testkit";

const attributeWithClasses = /\bclassName=(?:"([^"]*)"|\{((?:[^{}]|\{[^{}]*\})*)\})/g;
const comparison = /[!=]==\s*"[^"]*"/g;
const literalText = /"([^"]*)"|`([^`]*)`/g;
const completeClass = /^-?[a-z][\w:/.[\]()%-]*$/;

function componentFilesUnder(directory: string): string[] {
  return readdirSync(directory, { withFileTypes: true }).flatMap((entry) => {
    const path = join(directory, entry.name);
    if (entry.isDirectory()) {
      return entry.name === "ui" ? [] : componentFilesUnder(path);
    }
    return entry.name.endsWith(".tsx") && !entry.name.endsWith(".test.tsx") ? [path] : [];
  });
}

function classesWrittenIn(component: string): string[] {
  return [...component.matchAll(attributeWithClasses)].flatMap(([, text, expression = ""]) => {
    const texts =
      text === undefined
        ? [...expression.replace(comparison, "").matchAll(literalText)].map(
            ([, quoted, template]) => quoted ?? template ?? "",
          )
        : [text];
    return texts
      .flatMap((written) => written.replace(/\$\{[^}]*\}/g, "$").split(/\s+/))
      .filter((name) => completeClass.test(name));
  });
}

async function utilitiesOfTailwind(): Promise<(name: string) => boolean> {
  const theme = readFileSync(createRequire(import.meta.url).resolve("tailwindcss/theme.css"), "utf8");
  const themeOfTheDesk = /@theme inline \{[^}]*\}/.exec(deskSheet)?.[0] ?? "";
  const { build } = await compile(`${theme}\n${themeOfTheDesk}\n@tailwind utilities;`);
  const known = new Map<string, boolean>();
  return (name) => {
    const answer = known.get(name) ?? build([]).length < build([name]).length;
    known.set(name, answer);
    return answer;
  };
}

const styleSheets = deskStyleSheets().map((path) => readFileSync(path, "utf8"));
const deskSheet = styleSheets.find((sheet) => sheet.includes("@theme inline")) ?? "";
const classesOfTheSheets = new Set(
  styleSheets
    .flatMap((sheet) => [...sheet.matchAll(/\.([a-zA-Z][\w-]*)/g)].map(([, name = ""]) => name))
    .flatMap((name) => [name, name.replace(/--.*$/, "")]),
);

describe("classes of the desk", () => {
  let isAUtility: (name: string) => boolean;

  beforeAll(async () => {
    isAUtility = await utilitiesOfTailwind();
  });

  it("all have a rule, so none is left for the browser to draw on its own", () => {
    const withoutARule = deskSourceRoots
      .flatMap(componentFilesUnder)
      .flatMap((path) =>
        [...new Set(classesWrittenIn(readFileSync(path, "utf8")))]
          .filter((name) => !classesOfTheSheets.has(name) && !isAUtility(name))
          .map((name) => `${relative(deskRoot, path)}: ${name}`),
      );

    expect(withoutARule).toEqual([]);
  });

  it("are read in every way a component writes them", () => {
    const component = `<a className="one" /><a className={open ? "two two--open" : "three"} /><a className={\`four four--\${side} \${kind === "x" ? "five" : ""}\`} />`;

    expect(classesWrittenIn(component)).toEqual(expect.arrayContaining(["one", "two", "two--open", "three", "four"]));
  });
});
