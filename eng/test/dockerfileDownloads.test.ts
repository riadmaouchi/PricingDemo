import assert from "node:assert/strict";
import { readdirSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, it } from "node:test";
import { fileURLToPath } from "node:url";

const deployDirectory = fileURLToPath(new URL("../../deploy", import.meta.url));
const downloads = readdirSync(deployDirectory, { recursive: true, encoding: "utf8" })
  .filter((path) => path.endsWith("Dockerfile"))
  .flatMap((path) =>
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
