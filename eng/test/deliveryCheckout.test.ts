import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { deliveredReferenceOf, deliveryCheckoutOf, worktreeAddArguments, worktreeRemoveArguments } from "../deliveryCheckout.ts";

const commit = "0123456789abcdef0123456789abcdef01234567";

describe("delivery checkout", () => {
  it("checks the delivered commit out on its own, sharing the platform state of the repository", () => {
    const checkout = deliveryCheckoutOf("/work/PricingDemo", "/tmp", commit);

    assert.deepEqual(checkout, {
      directory: `/tmp/pricing-delivery/${commit}`,
      commit,
      linkedState: { link: `/tmp/pricing-delivery/${commit}/.local`, target: "/work/PricingDemo/.local" },
    });
    assert.deepEqual(worktreeAddArguments("/work/PricingDemo", checkout), ["-C", "/work/PricingDemo", "worktree", "add", "--detach", "--force", `/tmp/pricing-delivery/${commit}`, commit]);
    assert.deepEqual(worktreeRemoveArguments("/work/PricingDemo", checkout), ["-C", "/work/PricingDemo", "worktree", "remove", "--force", `/tmp/pricing-delivery/${commit}`]);
  });

  it("refuses anything that is not a commit", () => {
    assert.throws(() => deliveryCheckoutOf("/work", "/tmp", "main"), /Not a commit to deliver/);
    assert.throws(() => deliveryCheckoutOf("/work", "/tmp", "../../etc"), /Not a commit to deliver/);
  });

  it("delivers a branch, tag or commit by name, never an option nor a range", () => {
    assert.equal(deliveredReferenceOf(undefined), "HEAD");
    assert.equal(deliveredReferenceOf("feat/risk-strip"), "feat/risk-strip");
    assert.equal(deliveredReferenceOf("v0.3.0"), "v0.3.0");
    assert.equal(deliveredReferenceOf("HEAD~2"), "HEAD~2");
    assert.throws(() => deliveredReferenceOf("--upload-pack=touch /tmp/x"), /Not a branch, tag or commit/);
    assert.throws(() => deliveredReferenceOf("main..feature"), /Not a branch, tag or commit/);
    assert.throws(() => deliveredReferenceOf("a b"), /Not a branch, tag or commit/);
    assert.throws(() => deliveredReferenceOf(""), /Not a branch, tag or commit/);
  });
});

