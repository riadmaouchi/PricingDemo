import assert from "node:assert/strict";
import { readdirSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, it } from "node:test";
import { fileURLToPath } from "node:url";

const deployDirectory = fileURLToPath(new URL("../../deploy", import.meta.url));
const recipes = readdirSync(deployDirectory, { recursive: true, encoding: "utf8" }).filter((path) => path.endsWith("Dockerfile"));
const downloads = recipes.flatMap((path) =>
  readFileSync(join(deployDirectory, path), "utf8")
    .split("\n")
    .filter((line) => /\bcurl\s+-/.test(line))
    .map((line) => ({ path, command: line.trim() })),
  );

describe("downloads of the images", () => {
  it("start again on any failure, a transfer cut half way included", () => {
    assert.ok(downloads.length > 0);
    assert.deepEqual(
      downloads.filter(({ command }) => !/--retry \d+ --retry-all-errors --retry-max-time \d+/.test(command)),
      [],
    );
  });
});

describe("base images of the recipes", () => {
  it("are the exact ones that were tried, named by their digest", () => {
    const moving = recipes.flatMap((path) => {
      const starts = [...readFileSync(join(deployDirectory, path), "utf8").matchAll(/^FROM (?:--platform=\S+ )?(\S+)(?: AS (\S+))?/gm)];
      const stages = new Set(["scratch", ...starts.map(([, , stage]) => stage)]);
      return starts.map(([, image = ""]) => image).filter((image) => !stages.has(image) && !/@sha256:[0-9a-f]{64}$/.test(image)).map((image) => `${path}: ${image}`);
    });

    assert.ok(recipes.length > 0);
    assert.deepEqual(moving, []);
  });
});
