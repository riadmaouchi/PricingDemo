import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { observedRecoveryOf, type PodFailure, podFailures, recoveryProblemOf, recoveryReport } from "../podRecovery.ts";

const gateway: PodFailure = { name: "a gateway", selector: "app.kubernetes.io/name=gateway", toleratedGapSeconds: 60 };
const watched = (watch: object) => `Warning: reconnecting\n${JSON.stringify(watch)}\n`;

describe("recovery after losing a pod", () => {
  it("reads how long the trader saw no price from the last report of the watch", () => {
    const recovery = observedRecoveryOf(gateway, 2, `${watched({ longestGapSeconds: 90 })}${watched({ longestGapSeconds: 4.2, silenceAtEndSeconds: 0.3, spotIsStale: false })}`);

    assert.deepEqual(recovery, { failure: gateway, replicas: 2, interruptionSeconds: 4.2, silenceAtEndSeconds: 0.3, spotIsStale: false });
    assert.equal(recoveryProblemOf(recovery), undefined);
  });

  it("refuses an interruption longer than tolerated, and a stream that never came back", () => {
    const at = (longestGapSeconds: number, silenceAtEndSeconds: number) => recoveryProblemOf(observedRecoveryOf(gateway, 1, watched({ longestGapSeconds, silenceAtEndSeconds, spotIsStale: false })));

    assert.equal(at(60, 0), undefined);
    assert.equal(at(60.1, 0), "after losing a gateway, the trader saw no price for 60.1 s, more than the 60 s tolerated");
    assert.equal(at(1, 75), "after losing a gateway, the trader saw no price for 75 s, more than the 60 s tolerated");
  });

  it("refuses a chain that ends on a stale spot, and a watch that says nothing", () => {
    assert.equal(recoveryProblemOf(observedRecoveryOf(gateway, 1, watched({ longestGapSeconds: 1, silenceAtEndSeconds: 1, spotIsStale: true }))), "after losing a gateway, the chain ends on a stale or missing spot");
    assert.equal(recoveryProblemOf(observedRecoveryOf(gateway, 1, watched({ longestGapSeconds: 1, silenceAtEndSeconds: 1, spotIsStale: null }))), "after losing a gateway, the chain ends on a stale or missing spot");
    for (const unreadable of ["", "connection refused", "{ cut", watched({ longestGapSeconds: null })]) {
      assert.equal(recoveryProblemOf(observedRecoveryOf(gateway, 1, unreadable)), "after losing a gateway, the watch of the chain reported nothing readable");
    }
  });

  it("reports the time of each failure beside what is tolerated", () => {
    const report = recoveryReport([observedRecoveryOf(gateway, 2, watched({ longestGapSeconds: 4.2, silenceAtEndSeconds: 0, spotIsStale: false })), observedRecoveryOf(gateway, 1, "")]);

    assert.deepEqual(report.split("\n").slice(2), ["| a gateway | 2 | 4.2 s | 60 s |", "| a gateway | 1 | not measured | 60 s |"]);
  });

  it("loses each part of the platform once", () => {
    assert.equal(new Set(podFailures.map((failure) => failure.selector)).size, podFailures.length);
  });
});
