import { describe, expect, it } from "vitest";
import { companyStartsAfterSeconds, phaseOf, thresholdsPerPhase } from "./deskPhases.ts";

const besideOtherWork = { rampSeconds: 60, holdSeconds: 240, isAccompanied: true };

describe("the phases of a desk load", () => {
  it("starts the other work halfway through the hold", () => {
    expect(companyStartsAfterSeconds(besideOtherWork)).toBe(180);
  });

  it.each([
    [0, "ramping"],
    [59.9, "ramping"],
    [60, "quiet"],
    [179.9, "quiet"],
    [180, "accompanied"],
    [400, "accompanied"],
  ])("tells the phase at %s s: %s", (elapsedSeconds, phase) => {
    expect(phaseOf(elapsedSeconds, besideOtherWork)).toBe(phase);
  });

  it("stays quiet when nothing runs beside the traders", () => {
    expect(phaseOf(400, { ...besideOtherWork, isAccompanied: false })).toBe("quiet");
  });

  it("holds each phase to the threshold of the whole run, so that what runs beside cannot hide in its average", () => {
    expect(thresholdsPerPhase("desk_rfs_acceptance", "p(95)<500", besideOtherWork)).toEqual({
      desk_rfs_acceptance: ["p(95)<500"],
      "desk_rfs_acceptance{phase:quiet}": ["p(95)<500"],
      "desk_rfs_acceptance{phase:accompanied}": ["p(95)<500"],
    });
    expect(
      thresholdsPerPhase("desk_rfs_acceptance", "p(95)<500", { ...besideOtherWork, isAccompanied: false }),
    ).toEqual({
      desk_rfs_acceptance: ["p(95)<500"],
    });
  });
});
