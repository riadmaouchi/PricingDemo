import { describe, expect, it } from "vitest";
import { positionPictureOf, presetLegsOf, presetPictureOf } from "./presetPictures";

function heightsOf(path: string): number[] {
  return path.split(" ").map((point) => Number(point.slice(1).split(",")[1]));
}

describe("pictures of the presets", () => {
  it("draws a long call rising to the right and a long put rising to the left", () => {
    const call = heightsOf(presetPictureOf("Option", "Call", 60, 20));
    const put = heightsOf(presetPictureOf("Option", "Put", 60, 20));

    expect(call).toHaveLength(61);
    expect(call.at(0)).toBeGreaterThan(call.at(-1) ?? 0);
    expect(put.at(0)).toBeLessThan(put.at(-1) ?? 0);
  });

  it("draws a straddle as a valley, a butterfly as a peak and a spread flat at both ends", () => {
    const straddle = heightsOf(presetPictureOf("Straddle", "Call", 60, 20));
    const butterfly = heightsOf(presetPictureOf("Butterfly", "Call", 60, 20));
    const spread = heightsOf(presetPictureOf("CallSpread", "Call", 60, 20));

    expect(straddle[30]).toBeGreaterThan(straddle[0] ?? 0);
    expect(straddle[30]).toBeGreaterThan(straddle[60] ?? 0);
    expect(butterfly[30]).toBeLessThan(butterfly[0] ?? 0);
    expect(spread[0]).toBe(spread[5]);
    expect(spread[60]).toBe(spread[55]);
    expect(spread[0]).toBeGreaterThan(spread[60] ?? 0);
    expect(Math.min(...straddle)).toBeGreaterThanOrEqual(1);
    expect(Math.max(...straddle)).toBeLessThanOrEqual(19);
  });

  it("draws no calendar, whose two expiries have no single payoff", () => {
    expect(presetLegsOf("Calendar", "Call")).toBeNull();
    expect(presetPictureOf("Calendar", "Call", 60, 20)).toBe("");
  });

  it("builds each preset around one strike, as the ticket does", () => {
    expect(presetLegsOf("Strangle", "Call")).toEqual([
      { strike: 90, right: "Put", ratio: 1, direction: "Buy" },
      { strike: 110, right: "Call", ratio: 1, direction: "Buy" },
    ]);
    expect(presetLegsOf("PutSpread", "Call")).toEqual([
      { strike: 100, right: "Put", ratio: 1, direction: "Buy" },
      { strike: 90, right: "Put", ratio: 1, direction: "Sell" },
    ]);
  });

  it("draws a position long or short, a short call falling to the right", () => {
    const shortCall = heightsOf(positionPictureOf("Call", "Sell", 60, 20));
    const longCall = heightsOf(positionPictureOf("Call", "Buy", 60, 20));

    expect(shortCall.at(0)).toBeLessThan(shortCall.at(-1) ?? 0);
    expect(longCall).toEqual(heightsOf(presetPictureOf("Option", "Call", 60, 20)));
  });
});
