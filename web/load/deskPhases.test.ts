import { describe, expect, it } from "vitest";
import { backtestsStartAfterSeconds, phaseOf, thresholdsPerPhase } from "./deskPhases.ts";

const withBacktests = { rampSeconds: 60, holdSeconds: 240, runsBacktests: true };

describe("the phases of a desk load", () => {
  it("starts the backtests halfway through the hold", () => {
    expect(backtestsStartAfterSeconds(withBacktests)).toBe(180);
  });

  it.each([
    [0, "ramping"],
    [59.9, "ramping"],
    [60, "quiet"],
    [179.9, "quiet"],
    [180, "backtests"],
    [400, "backtests"],
  ])("tells the phase at %s s: %s", (elapsedSeconds, phase) => {
    expect(phaseOf(elapsedSeconds, withBacktests)).toBe(phase);
  });

  it("stays quiet when no backtest runs", () => {
    expect(phaseOf(400, { ...withBacktests, runsBacktests: false })).toBe("quiet");
  });

  it("holds each phase to the threshold of the whole run, so that backtests cannot hide in its average", () => {
    expect(thresholdsPerPhase("desk_rfs_acceptance", "p(95)<500", withBacktests)).toEqual({
      desk_rfs_acceptance: ["p(95)<500"],
      "desk_rfs_acceptance{phase:quiet}": ["p(95)<500"],
      "desk_rfs_acceptance{phase:backtests}": ["p(95)<500"],
    });
    expect(thresholdsPerPhase("desk_rfs_acceptance", "p(95)<500", { ...withBacktests, runsBacktests: false })).toEqual({
      desk_rfs_acceptance: ["p(95)<500"],
    });
  });
});
