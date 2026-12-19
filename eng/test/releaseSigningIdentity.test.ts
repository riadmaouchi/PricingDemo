import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { describe, it } from "node:test";
import { parse } from "yaml";

const values = parse(readFileSync(new URL("../../deploy/helm/pricing-platform/values.yaml", import.meta.url), "utf8")) as {
  supplyChain: { signingIdentityRegularExpression: string };
};
const signedByTheRelease = new RegExp(values.supplyChain.signingIdentityRegularExpression);
const workflowIdentity = (workflow: string, reference: string) => `https://github.com/riadmaouchi/PricingDemo/.github/workflows/${workflow}@${reference}`;

describe("identity Kyverno requires on the images of staging and production", () => {
  it("is the release job of the CI workflow, run on a version tag", () => {
    assert.match(workflowIdentity("ci.yml", "refs/tags/v0.3.0"), signedByTheRelease);
    assert.match(workflowIdentity("ci.yml", "refs/tags/v12.40.7"), signedByTheRelease);
  });

  it("refuses an image signed from a branch, a pull request, another workflow or another repository", () => {
    assert.doesNotMatch(workflowIdentity("ci.yml", "refs/heads/main"), signedByTheRelease);
    assert.doesNotMatch(workflowIdentity("ci.yml", "refs/pull/270/merge"), signedByTheRelease);
    assert.doesNotMatch(workflowIdentity("ci.yml", "refs/tags/v0.3.0-rc.1"), signedByTheRelease);
    assert.doesNotMatch(workflowIdentity("watches.yml", "refs/tags/v0.3.0"), signedByTheRelease);
    assert.doesNotMatch(workflowIdentity("ci.yml", "refs/tags/v0.3.0").replace("riadmaouchi/PricingDemo", "someone/PricingDemo"), signedByTheRelease);
    assert.doesNotMatch(workflowIdentity("ciXyml", "refs/tags/v0.3.0"), signedByTheRelease);
  });
});
