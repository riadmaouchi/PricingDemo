import { describe, expect, it } from "vitest";
import { strikeBelowTheForwardLine } from "./forwardLine";

describe("forward line of the chain", () => {
  it("is drawn above the first strike at or above the forward, whatever the order of the strikes", () => {
    expect(strikeBelowTheForwardLine([45_000, 40_000, 50_000], 44_850)).toBe(45_000);
    expect(strikeBelowTheForwardLine([40_000, 45_000, 50_000], 45_000)).toBe(45_000);
  });

  it("is not drawn when the forward lies outside the strikes or is unknown", () => {
    expect(strikeBelowTheForwardLine([40_000, 45_000], 39_000)).toBeNull();
    expect(strikeBelowTheForwardLine([40_000, 45_000], 46_000)).toBeNull();
    expect(strikeBelowTheForwardLine([40_000, 45_000], Number.NaN)).toBeNull();
    expect(strikeBelowTheForwardLine([], 44_000)).toBeNull();
  });
});
