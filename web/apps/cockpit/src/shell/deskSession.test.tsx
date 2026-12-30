import { afterEach, describe, expect, it, vi } from "vitest";
import {
  absenceEndingASessionInMilliseconds as absence,
  deskSessionKey,
  endOfThePreviousSession,
  keptDeskSession,
  presentIn,
  readDeskSession,
  rememberPresence,
} from "./deskSession";

describe("session of a trader on the desk", () => {
  afterEach(() => {
    vi.restoreAllMocks();
    window.localStorage.clear();
  });

  it("goes on while the trader comes back within the hour, and starts again after it", () => {
    const first = presentIn(null, 1_000);
    expect(first).toEqual({ presentAt: 1_000, previousEndedAt: null });

    const same = presentIn(first, 1_000 + absence);
    expect(same).toEqual({ presentAt: 1_000 + absence, previousEndedAt: null });

    const next = presentIn(same, 1_001 + 2 * absence);
    expect(next).toEqual({ presentAt: 1_001 + 2 * absence, previousEndedAt: 1_000 + absence });
    expect(presentIn(next, 1_002 + 2 * absence).previousEndedAt).toBe(1_000 + absence);
  });

  it("knows when the previous one ended, whether the new presence was kept already or not", () => {
    expect(endOfThePreviousSession(null, 5_000)).toBeNull();
    expect(endOfThePreviousSession({ presentAt: 1_000, previousEndedAt: null }, 1_000 + absence)).toBeNull();
    expect(endOfThePreviousSession({ presentAt: 1_000, previousEndedAt: 200 }, 1_000 + absence)).toBe(200);
    expect(endOfThePreviousSession({ presentAt: 1_000, previousEndedAt: 200 }, 1_001 + absence)).toBe(1_000);
  });

  it("is kept in the browser, and forgotten when what was kept cannot be read", () => {
    rememberPresence(1_000);
    rememberPresence(1_001 + absence);
    expect(keptDeskSession()).toEqual({ presentAt: 1_001 + absence, previousEndedAt: 1_000 });

    for (const kept of [null, "{", "3", '{"presentAt":"soon","previousEndedAt":null}', '{"presentAt":1}']) {
      expect(readDeskSession(kept)).toBeNull();
    }
    window.localStorage.setItem(deskSessionKey, "{");
    expect(keptDeskSession()).toBeNull();
  });

  it("does without a browser that refuses to keep anything", () => {
    vi.spyOn(Storage.prototype, "getItem").mockImplementation(() => {
      throw new Error("refused");
    });
    vi.spyOn(Storage.prototype, "setItem").mockImplementation(() => {
      throw new Error("refused");
    });
    expect(() => rememberPresence(1_000)).not.toThrow();
    expect(keptDeskSession()).toBeNull();
  });
});
