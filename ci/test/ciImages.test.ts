import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { ciImageReferencesOf, ciImageReferencesText, contentTagOf, projectClosureOf, registryOfReference, reuseSummaryOf } from "../src/ciImages.ts";

describe("images the platform check reuses", () => {
  it("tags an image by the content of its inputs, whatever the order they were read in", () => {
    const packageJson = { path: "web/package.json", content: "{}" };
    const files = [{ path: "web/src/App.tsx", content: "app" }, packageJson];
    const tag = contentTagOf(files, "recipe");

    assert.match(tag, /^c-[0-9a-f]{16}$/);
    assert.equal(contentTagOf([...files].reverse(), "recipe"), tag);
    assert.notEqual(contentTagOf([{ path: "web/src/App.tsx", content: "changed" }, packageJson], "recipe"), tag);
    assert.notEqual(contentTagOf(files, "another recipe"), tag);
    assert.notEqual(contentTagOf([{ path: "web/src/Other.tsx", content: "app" }, packageJson], "recipe"), tag);
  });

  it("follows project references through the whole closure, once each, even in a cycle", () => {
    const references: Record<string, string[]> = {
      "src/Gateway/Gateway": ["src/Pricing/Pricing.Contracts", "src/ServiceDefaults"],
      "src/Pricing/Pricing.Contracts": ["src/ServiceDefaults"],
      "src/ServiceDefaults": ["src/Gateway/Gateway"],
    };

    assert.deepEqual(projectClosureOf("src/Gateway/Gateway", (directory) => references[directory] ?? []), [
      "src/Gateway/Gateway",
      "src/Pricing/Pricing.Contracts",
      "src/ServiceDefaults",
    ]);
  });

  it("writes the references as name=reference pairs and reads them back, ignoring empty entries", () => {
    const text = ciImageReferencesText("ghcr.io/owner/pricing-ci", [
      { name: "gateway", tag: "c-0123456789abcdef" },
      { name: "web", tag: "c-fedcba9876543210" },
    ]);

    assert.equal(text, "gateway=ghcr.io/owner/pricing-ci/gateway:c-0123456789abcdef,web=ghcr.io/owner/pricing-ci/web:c-fedcba9876543210");
    assert.deepEqual([...ciImageReferencesOf(text)], [
      ["gateway", "ghcr.io/owner/pricing-ci/gateway:c-0123456789abcdef"],
      ["web", "ghcr.io/owner/pricing-ci/web:c-fedcba9876543210"],
    ]);
    assert.equal(ciImageReferencesOf("").size, 0);
    assert.equal(ciImageReferencesOf("gateway=,=ghcr.io/x").size, 0);
  });

  it("names the registry of a reference and tells which images were reused and which were built", () => {
    assert.equal(registryOfReference("ghcr.io/owner/pricing-ci/web:c-1"), "ghcr.io");
    assert.equal(reuseSummaryOf(["web", "gateway"], []), "platform images reused: gateway, web; built: none");
    assert.equal(reuseSummaryOf([], ["web"]), "platform images reused: none; built: web");
  });
});
