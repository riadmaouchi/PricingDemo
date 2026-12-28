import assert from "node:assert/strict";
import { readdirSync, readFileSync } from "node:fs";
import { describe, it } from "node:test";
import { fileURLToPath } from "node:url";

const repositoryFile = (path: string) => fileURLToPath(new URL(`../../${path}`, import.meta.url));
const contentOf = (path: string) => readFileSync(repositoryFile(path));
const drawings = readdirSync(repositoryFile("branding"), { recursive: true, encoding: "utf8" })
  .filter((path) => path.endsWith(".svg"))
  .map((path) => ({ path, content: contentOf(`branding/${path}`).toString("utf8") }));

const originalOfCopies: Readonly<Record<string, string>> = {
  "web/public/favicon.svg": "branding/favicon.svg",
  "web/public/favicon.ico": "branding/favicon.ico",
  "web/public/apple-touch-icon.png": "branding/apple-touch-icon.png",
  "web/packages/desk-kit/src/shell/brand-mark.svg": "branding/monochrome/logo-icon-midnight.svg",
  "site/public/favicon.svg": "branding/favicon.svg",
  "site/public/favicon.ico": "branding/favicon.ico",
  "site/public/apple-touch-icon.png": "branding/apple-touch-icon.png",
  "site/public/social-preview.png": "branding/social-preview.png",
  "site/src/assets/logo-dark.svg": "branding/logo-dark.svg",
  "site/src/assets/logo-light.svg": "branding/logo-light.svg",
};

describe("brand assets", () => {
  it("are plain vector drawings: no image, filter, script nor outside reference", () => {
    assert.ok(drawings.length >= 10);
    const refused = /<(image|filter|script|foreignObject|animate)\b|\bhref=|data:|url\((?!#)/i;
    assert.deepEqual(drawings.filter(({ content }) => refused.test(content)).map(({ path }) => path), []);
  });

  it("scale from their view box and say their name to a screen reader", () => {
    const incomplete = drawings.filter(
      ({ content }) => !/^<svg xmlns="http:\/\/www\.w3\.org\/2000\/svg" viewBox="0 0 \d+ \d+"/.test(content) || !content.includes("<title>MINT"),
    );
    assert.deepEqual(incomplete.map(({ path }) => path), []);
  });

  it("are the same in the applications and on the documentation site as in the brand folder", () => {
    const outdated = Object.entries(originalOfCopies).filter(([copy, original]) => !contentOf(copy).equals(contentOf(original)));
    assert.deepEqual(outdated, []);
  });

  it("give link previews an image of 1200 by 630 pixels", () => {
    const preview = contentOf("branding/social-preview.png");
    assert.deepEqual([preview.readUInt32BE(16), preview.readUInt32BE(20)], [1200, 630]);
  });
});
