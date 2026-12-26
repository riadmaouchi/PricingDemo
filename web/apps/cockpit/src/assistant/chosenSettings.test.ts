import { describe, expect, it } from "vitest";
import { autonomiesOpenedFor, settingsToSend } from "./chosenSettings";
import { actionSetting } from "./proposalDecisions.testkit";

const widening = actionSetting({ action: "WidenSpread", bound: 2, mostAutonomy: "Bounded", mostBound: 3 });

describe("settings chosen for the assistant", () => {
  it("offers no more than the desk opened, and a limit only where the desk set one", () => {
    expect(autonomiesOpenedFor(actionSetting({ mostAutonomy: "Propose" }))).toEqual(["Off", "Propose"]);
    expect(autonomiesOpenedFor(actionSetting({ mostAutonomy: "Auto" }))).toEqual(["Off", "Propose", "Auto"]);
    expect(autonomiesOpenedFor(widening)).toEqual(["Off", "Propose", "Bounded"]);
  });

  it("sends every action, changed or not, since one left out goes back to being proposed", () => {
    const pulling = actionSetting({ autonomy: "Auto" });

    expect(settingsToSend([pulling, widening], { WidenSpread: { autonomy: "Off" } }, "en")).toEqual([
      { action: "PullPrice", autonomy: "Auto", bound: 0 },
      { action: "WidenSpread", autonomy: "Off", bound: 2 },
    ]);
  });

  it.each([
    ["1.5", "en", 1.5],
    ["1,5", "fr", 1.5],
    ["3", "en", 3],
  ] as const)("reads a limit of %s typed in %s", (typedBound, language, bound) => {
    const changes = { WidenSpread: { autonomy: "Bounded", typedBound } } as const;

    expect(settingsToSend([widening], changes, language)).toEqual([
      { action: "WidenSpread", autonomy: "Bounded", bound },
    ]);
  });

  it.each(["", "abc", "0", "3.1"])("sends nothing while a limit reads %j", (typedBound) => {
    expect(settingsToSend([widening], { WidenSpread: { autonomy: "Bounded", typedBound } }, "en")).toBeNull();
  });

  it("forgets a limit typed for an action that no longer runs alone", () => {
    const changes = { WidenSpread: { autonomy: "Propose", typedBound: "abc" } } as const;

    expect(settingsToSend([widening], changes, "en")).toEqual([
      { action: "WidenSpread", autonomy: "Propose", bound: 2 },
    ]);
  });
});
