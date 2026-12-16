import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { daggerCacheDecision, deliveredTagsOf, obsoleteBuildTags, trimOutcome } from "../workstationCleaning.ts";

describe("workstation cleaning", () => {
  it("keeps the tags of the current and previous deliveries", () => {
    const kept = deliveredTagsOf(["imageTags:\n  gateway: c-1\n  web: c-2\n", "imageTags:\n  gateway: c-0\n"]);

    assert.deepEqual([...kept].sort(), ["c-0", "c-1", "c-2"]);
    assert.deepEqual(obsoleteBuildTags(["c-0", "c-1", "c-9", "build-3", "0.1.0", "latest"], kept), ["c-9", "build-3"]);
    assert.deepEqual(obsoleteBuildTags(["c-9"], new Set()), []);
  });

  it("removes an engine restarting in a loop, prunes a cache above its cap, keeps the rest", () => {
    assert.equal(daggerCacheDecision(21, 3, 15), "remove-restarting-engine");
    assert.equal(daggerCacheDecision(0, 16, 15), "prune-above-cap");
    assert.equal(daggerCacheDecision(0, 15, 15), "keep");
    assert.equal(daggerCacheDecision(0, undefined, 15), "keep");
  });

  it("says why trimming the machine disk failed instead of claiming fstrim is missing", () => {
    assert.equal(trimOutcome(0, "/: 59.5 GiB trimmed on /dev/vda4\n"), "/: 59.5 GiB trimmed on /dev/vda4");
    assert.equal(trimOutcome(0, ""), "nothing to trim");
    assert.match(trimOutcome(255, "ssh: connect to host localhost port 53813: Connection refused"), /did not answer over SSH .*Connection refused/);
    assert.equal(trimOutcome(127, "sudo: fstrim: command not found"), "fstrim is not installed in the machine");
    assert.equal(trimOutcome(1, "fstrim: /: the discard operation is not supported"), "fstrim failed: fstrim: /: the discard operation is not supported");
  });
});
