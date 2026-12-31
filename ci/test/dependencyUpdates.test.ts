import assert from "node:assert/strict";
import { readdirSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, it } from "node:test";

type ImageManager = { managerFilePatterns: string[]; matchStrings: string[] };

const repository = new URL("../..", import.meta.url).pathname;
const [imageManager] = (JSON.parse(readFileSync(join(repository, "renovate.json"), "utf8")) as { customManagers: ImageManager[] }).customManagers;
const watchedFiles = imageManager.managerFilePatterns.map((pattern) => new RegExp(pattern.slice(1, -1)));
const pinnedImage = /"[^"\s]+@sha256:[a-f0-9]{64}"/g;

const pipelineFiles = readdirSync(join(repository, "ci/src"), { recursive: true, encoding: "utf8" })
  .filter((file) => file.endsWith(".ts"))
  .map((file) => `ci/src/${file}`);

describe("updates of the images the pipeline runs", () => {
  it("watches every image pinned in the pipeline, whatever the file it is moved to", () => {
    const pinned = pipelineFiles.flatMap((file) => {
      const text = readFileSync(join(repository, file), "utf8");
      const isWatched = watchedFiles.some((pattern) => pattern.test(file));
      const seen = isWatched ? imageManager.matchStrings.flatMap((pattern) => [...text.matchAll(new RegExp(pattern, "g"))].map(([match]) => match)) : [];
      return [...text.matchAll(pinnedImage)].map(([image]) => ({ image, file, isSeen: seen.some((match) => match.includes(image)) }));
    });

    assert.ok(pinned.length > 0);
    assert.deepEqual(pinned.filter(({ isSeen }) => !isSeen), []);
  });
});

describe("PostgreSQL of the managed databases", () => {
  it("has one major version on Azure, in the client that prepares the roles and in the server they are checked on", () => {
    const majorIn = (file: string, pattern: RegExp) => pattern.exec(readFileSync(join(repository, file), "utf8"))?.[1];
    const onAzure = majorIn("deploy/helm/azure-foundations/values.yaml", /^postgresql:\n {2}version: "(\d+)"/m);

    assert.ok(onAzure);
    assert.equal(majorIn("deploy/helm/pricing-platform/values.yaml", /clientImage: postgres:(\d+)/), onAzure);
    assert.equal(majorIn("ci/src/checks/deployment.ts", /managedDatabaseImage = "postgres:(\d+)/), onAzure);
  });
});
