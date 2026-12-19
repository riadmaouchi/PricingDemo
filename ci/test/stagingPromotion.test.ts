import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { verdictOf } from "../plan/pullRequestTitle.ts";
import { promotedEnvironment, promotionBranchOf, promotionTitleOf } from "../src/stagingPromotion.ts";

describe("promotion of a release to staging", () => {
  const staging = "kubeContext: staging\nimageRegistry: ghcr.io/riadmaouchi/pricing\nimageTag: 0.5.0\nkyverno: true\n";

  it("sets the image tag of staging to the released version and nothing else", () => {
    assert.equal(promotedEnvironment(staging, "0.6.0"), "kubeContext: staging\nimageRegistry: ghcr.io/riadmaouchi/pricing\nimageTag: 0.6.0\nkyverno: true\n");
    assert.equal(promotedEnvironment('imageTag: "0.1.0"\n', "1.0.0"), "imageTag: 1.0.0\n");
  });

  it("refuses a version that was not released or an environment without a tag", () => {
    assert.throws(() => promotedEnvironment(staging, "0.6.0-rc.1"), /not a released version/);
    assert.throws(() => promotedEnvironment(staging, "v0.6.0"), /not a released version/);
    assert.throws(() => promotedEnvironment("kyverno: true\n", "0.6.0"), /no imageTag/);
  });

  it("opens a pull request whose title the title check accepts and which releases nothing", () => {
    const verdict = verdictOf(promotionTitleOf("0.6.0"));

    assert.equal(verdict.valid, true);
    assert.equal(verdict.bump, "none");
    assert.equal(promotionBranchOf("0.6.0"), "promote/staging-v0.6.0");
  });
});
