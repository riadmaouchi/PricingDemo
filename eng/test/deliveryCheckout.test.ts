import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { deliveredCommitOf, deliveryCheckoutOf, referenceListArguments, referencesOf, worktreeAddArguments, worktreeRemoveArguments } from "../deliveryCheckout.ts";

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

  it("delivers a branch, a remote branch, a tag or a commit that git itself lists, and nothing else", () => {
    const head = "1111111111111111111111111111111111111111";
    const tagged = "2222222222222222222222222222222222222222";
    const references = referencesOf(
      ["main 3333333333333333333333333333333333333333 ", "origin/feat/risk-strip 4444444444444444444444444444444444444444 ", `v0.3.0 5555555555555555555555555555555555555555 ${tagged}`, ""].join("\n"),
      head,
    );
    const commits = [head, tagged, "abcdef0123456789abcdef0123456789abcdef01", "abcdef0999999999999999999999999999999999"];

    assert.equal(deliveredCommitOf(undefined, references, commits), head);
    assert.equal(deliveredCommitOf("main", references, commits), "3333333333333333333333333333333333333333");
    assert.equal(deliveredCommitOf("origin/feat/risk-strip", references, commits), "4444444444444444444444444444444444444444");
    assert.equal(deliveredCommitOf("v0.3.0", references, commits), tagged);
    assert.equal(deliveredCommitOf("abcdef01", references, commits), "abcdef0123456789abcdef0123456789abcdef01");
    assert.throws(() => deliveredCommitOf("abcdef0", references, commits), /Not a branch, tag or commit/);
    assert.throws(() => deliveredCommitOf("--upload-pack=touch /tmp/x", references, commits), /Not a branch, tag or commit/);
    assert.throws(() => deliveredCommitOf("HEAD~2", references, commits), /Not a branch, tag or commit/);
    assert.throws(() => deliveredCommitOf("abc", references, commits), /Not a branch, tag or commit/);
    assert.deepEqual(referenceListArguments("/work"), ["-C", "/work", "for-each-ref", "--format=%(refname:short) %(objectname) %(*objectname)", "refs/heads", "refs/remotes", "refs/tags"]);
  });
});

