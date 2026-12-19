import { describe, expect, it } from "vitest";
import { defaultDeskLayout, deskLayoutOf, sidePanelPercentOf } from "./deskLayout";

describe("desk layout", () => {
  it("reads a saved layout and falls back on the default for anything it does not know", () => {
    expect(deskLayoutOf({ sidePanel: "sheets", sidePanelPercent: 40 })).toEqual({
      sidePanel: "sheets",
      sidePanelPercent: 40,
    });
    expect(deskLayoutOf({ sidePanel: "chart", sidePanelPercent: 40 })).toEqual({
      sidePanel: "none",
      sidePanelPercent: 40,
    });
    expect(deskLayoutOf({ sidePanel: "positions", sidePanelPercent: "wide" })).toEqual({
      sidePanel: "positions",
      sidePanelPercent: 35,
    });
    expect(deskLayoutOf(null)).toEqual(defaultDeskLayout);
  });

  it("keeps the side panel between a fifth and seven tenths of the screen, in whole percents", () => {
    expect(sidePanelPercentOf(5)).toBe(20);
    expect(sidePanelPercentOf(90)).toBe(70);
    expect(sidePanelPercentOf(33.6)).toBe(34);
    expect(sidePanelPercentOf(Number.NaN)).toBe(35);
  });
});
