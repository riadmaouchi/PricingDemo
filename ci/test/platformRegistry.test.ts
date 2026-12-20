import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { k3sRegistries, platformImageReference, platformImageRegistry } from "../src/platformRegistry.ts";

describe("platform registry", () => {
  it("names each image the way the chart renders it, under the registry the platform is installed with", () => {
    assert.equal(platformImageRegistry, "registry:5000/pricing");
    assert.equal(platformImageReference("instruments-api", "local"), "registry:5000/pricing/instruments-api:local");
  });

  it("lets k3s pull from the registry over plain HTTP, and from Docker Hub through the mirror the runners use", () => {
    assert.equal(
      k3sRegistries(),
      'mirrors:\n  "registry:5000":\n    endpoint:\n      - "http://registry:5000"\n  "docker.io":\n    endpoint:\n      - "https://mirror.gcr.io"\n',
    );
  });
});
