import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { experimentDocument, gapsOf, podUsageLines, sessionCookieOf, startedWithin, streamVerdict } from "../platformResilience.ts";

describe("platform resilience tools", () => {
  it("sends the desk session cookies of a curl cookie jar, never those of the identity provider", () => {
    const jar = ["# Netscape HTTP Cookie File", "#HttpOnly_pricing.localtest.me\tFALSE\t/\tTRUE\t0\t__Host-desk\tsession-1", "identity.pricing.localtest.me\tFALSE\t/\tTRUE\t0\tKEYCLOAK\tk", "pricing.localtest.me\tFALSE\t/\tTRUE\t0\tculture\tfr", "broken line", ""].join("\n");

    assert.equal(sessionCookieOf(jar), "__Host-desk=session-1; culture=fr");
  });

  it("finds one experiment among the chaos documents", () => {
    const experiments = "kind: PodChaos\nmetadata:\n  name: kill-one-gateway\n---\nkind: NetworkChaos\nmetadata:\n  name: slow-messaging-broker\n";

    assert.equal(experimentDocument(experiments, "slow-messaging-broker"), "kind: NetworkChaos\nmetadata:\n  name: slow-messaging-broker\n");
    assert.equal(experimentDocument(experiments, "kill-one-silo"), undefined);
  });

  it("reports the cores and memory of the gateway and silo containers only", () => {
    const stat = (pod: string, container: string, nanoCores: string, bytes: string) => ({ attributes: { labels: { "io.kubernetes.pod.name": pod, "io.kubernetes.container.name": container } }, cpu: { usageNanoCores: { value: nanoCores } }, memory: { workingSetBytes: { value: bytes } } });

    const lines = podUsageLines({ stats: [stat("gateway-1", "gateway", "250000000", `${200 * 2 ** 20}`), stat("keycloak-0", "keycloak", "1", "1"), stat("pricing-silo-0", "", "1", "1"), stat("pricing-silo-1", "silo", "0", "0")] });

    assert.deepEqual(lines, [`  ${"gateway-1".padEnd(40)}  0.25 core   200 MB`]);
  });

  it("measures the gaps of a stream and judges them against the tolerated gap", () => {
    const quiet = gapsOf({ startedAt: 0, endedAt: 30_000, lastReceivedAt: undefined, longestGapMilliseconds: 0 });
    const lively = gapsOf({ startedAt: 0, endedAt: 30_000, lastReceivedAt: 29_000, longestGapMilliseconds: 4_260 });

    assert.deepEqual(quiet, { longestGapSeconds: 30, silenceAtEndSeconds: Number.POSITIVE_INFINITY });
    assert.deepEqual(lively, { longestGapSeconds: 4.3, silenceAtEndSeconds: 1 });
    assert.deepEqual(streamVerdict(false, quiet, 15), { exitCode: 1, problem: "no theoretical values received" });
    assert.deepEqual(streamVerdict(true, { longestGapSeconds: 16, silenceAtEndSeconds: 1 }, 15), { exitCode: 2, problem: "theoretical values interrupted for more than 15 s" });
    assert.deepEqual(streamVerdict(true, lively, 15), { exitCode: 0 });
    assert.deepEqual(streamVerdict(true, { longestGapSeconds: 99, silenceAtEndSeconds: 99 }, undefined), { exitCode: 0 });
  });
});

describe("reaching the desk", () => {
  const refusing = (refusals: number) => {
    const calls = { count: 0 };
    const start = async () => {
      calls.count += 1;
      if (calls.count <= refusals) {
        throw new Error(`refused ${calls.count}`);
      }
    };
    return { calls, start };
  };

  it("tries again while the desk refuses the connection, and stops once it is open", async () => {
    const { calls, start } = refusing(2);
    await startedWithin(start, 5, 0);
    assert.equal(calls.count, 3);
  });

  it("gives up with the last refusal", async () => {
    const { calls, start } = refusing(9);
    await assert.rejects(startedWithin(start, 3, 0), /refused 3/);
    assert.equal(calls.count, 3);
  });
});
