import { describe, expect, it } from "vitest";
import { isPositive } from "./positiveNumber";

describe("positive number", () => {
  it("accepts only numbers above zero, never zero, a negative number or a missing value", () => {
    expect(isPositive(0.01)).toBe(true);
    expect(isPositive(0)).toBe(false);
    expect(isPositive(-1)).toBe(false);
    expect(isPositive(Number.NaN)).toBe(false);
  });
});
