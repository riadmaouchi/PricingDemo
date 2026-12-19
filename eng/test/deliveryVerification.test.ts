import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { chainWatchEnvironmentOf, chainWatchOf, deliveryProblemsOf, nearestExpiryOf, servesADevelopmentCertificate } from "../deliveryVerification.ts";

describe("verification of a delivery", () => {
  it("watches the nearest expiry not yet passed", () => {
    assert.equal(nearestExpiryOf(["2026-12-25", "2026-12-18", "2026-12-19", "2027-03-26"], "2026-12-19"), "2026-12-19");
    assert.equal(nearestExpiryOf(["2027-03-26", "2026-12-25"], "2026-12-20"), "2026-12-25");
    assert.equal(nearestExpiryOf(["2026-12-18", 42, "soon"], "2026-12-19"), undefined);
    assert.equal(nearestExpiryOf({ expiries: [] }, "2026-12-19"), undefined);
  });

  it("reads the summary the option chain watch prints last", () => {
    const summary = JSON.stringify({ snapshots: 1, deltas: 30, spot: 46_800, spotIsStale: false });

    assert.deepEqual(chainWatchOf(`connecting\n${summary}\n`), { snapshots: 1, deltas: 30, spot: 46_800, spotIsStale: false });
    assert.deepEqual(chainWatchOf(JSON.stringify({ snapshots: 0, deltas: 0 })), { snapshots: 0, deltas: 0, spot: null, spotIsStale: null });
    assert.equal(chainWatchOf("no theoretical values received"), undefined);
    assert.equal(chainWatchOf(JSON.stringify({ snapshots: "1", deltas: 0 })), undefined);
  });

  it("accepts a chain streaming on a fresh spot and names everything else", () => {
    assert.deepEqual(deliveryProblemsOf({ snapshots: 1, deltas: 12, spot: 46_800, spotIsStale: false }), []);
    assert.deepEqual(deliveryProblemsOf({ snapshots: 1, deltas: 0, spot: 46_800, spotIsStale: true }), ["the spot of the chain is stale"]);
    assert.deepEqual(deliveryProblemsOf({ snapshots: 1, deltas: 0, spot: 46_800, spotIsStale: null }), ["the spot of the chain is stale"]);
    assert.deepEqual(deliveryProblemsOf({ snapshots: 0, deltas: 0, spot: null, spotIsStale: null }), ["no snapshot of theoretical values reached the trader", "the chain carries no spot"]);
    assert.deepEqual(deliveryProblemsOf(undefined), ["the option chain watch reported nothing readable"]);
  });

  it("trusts the development certificate of a local platform only, never a real host", () => {
    assert.equal(servesADevelopmentCertificate("https://pricing.localtest.me:8443"), true);
    assert.equal(servesADevelopmentCertificate("https://client.pricing.localtest.me:8443/client.html"), true);
    assert.equal(servesADevelopmentCertificate("https://localhost:5173"), true);
    assert.equal(servesADevelopmentCertificate("https://pricing.example.com"), false);
    assert.equal(servesADevelopmentCertificate("https://localtest.me.example.com"), false);
    assert.deepEqual(chainWatchEnvironmentOf("https://pricing.localtest.me:8443"), { NODE_TLS_REJECT_UNAUTHORIZED: "0", NODE_NO_WARNINGS: "1" });
    assert.deepEqual(chainWatchEnvironmentOf("https://pricing.example.com"), {});
  });
});
