import { describe, expect, it } from "vitest";
import { deskTestInstant } from "./testSetup";

describe("desk tests", () => {
  it("read a frozen calendar, so fixture expiries never expire as real days pass", () => {
    expect(Date.now()).toBe(deskTestInstant);
    expect(new Date().toISOString()).toBe("2026-12-03T10:00:00.000Z");
  });
});
