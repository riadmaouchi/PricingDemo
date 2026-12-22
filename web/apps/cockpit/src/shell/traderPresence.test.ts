import { describe, expect, it } from "vitest";
import { isTraderPresent, recentInteractionInMilliseconds } from "./traderPresence";

describe("presence of the trader", () => {
  it("is present while the cockpit is visible and the trader interacted within the last minute", () => {
    expect(isTraderPresent(1_000, 1_000 + recentInteractionInMilliseconds, true)).toBe(true);
    expect(isTraderPresent(1_000, 1_001 + recentInteractionInMilliseconds, true)).toBe(false);
    expect(isTraderPresent(1_000, 1_000, false)).toBe(false);
  });
});
