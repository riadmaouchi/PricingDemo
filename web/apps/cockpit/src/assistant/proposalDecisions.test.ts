import { describe, expect, it } from "vitest";
import { type AssistantActionsRead, nextReadIn, proposalsAt, secondsLeft } from "./proposalDecisions";
import { proposal } from "./proposalDecisions.testkit";

const now = Date.parse("2026-12-03T10:00:00Z");
const at = (seconds: number) => new Date(now + seconds * 1_000).toISOString();

describe("assistant proposals", () => {
  it("counts whole seconds until a proposal expires, never below zero", () => {
    expect(secondsLeft(proposal({ expiresAt: at(29.2) }), now)).toBe(30);
    expect(secondsLeft(proposal({ expiresAt: at(-5) }), now)).toBe(0);
  });

  it("lets only a waiting proposal still in time be decided", () => {
    const { waiting, settled } = proposalsAt(
      [
        proposal({ id: "open", expiresAt: at(1) }),
        proposal({ id: "late", expiresAt: at(0) }),
        proposal({ id: "done", status: "Done", expiresAt: at(30) }),
      ],
      now,
    );

    expect(waiting.map(({ id }) => id)).toEqual(["open"]);
    expect(settled.map(({ id }) => id)).toEqual(["done"]);
  });

  it("reads the proposals often only while one waits or an answer may bring one", () => {
    const offered: AssistantActionsRead = {
      isSwitchedOff: false,
      offeredActions: ["PullPrice"],
      settings: [],
      proposals: [proposal({ status: "Done" })],
    };

    expect(nextReadIn(offered, false)).toBe(15_000);
    expect(nextReadIn(offered, true)).toBe(2_000);
    expect(nextReadIn({ ...offered, proposals: [proposal()] }, false)).toBe(2_000);
    expect(nextReadIn({ ...offered, offeredActions: [] }, true)).toBe(false);
    expect(nextReadIn(undefined, true)).toBe(false);
  });

  it("recalls the five latest decisions", () => {
    const decided = ["1", "2", "3", "4", "5", "6"].map((id) => proposal({ id, status: "Rejected" }));

    expect(proposalsAt(decided, now).settled.map(({ id }) => id)).toEqual(["1", "2", "3", "4", "5"]);
  });
});
