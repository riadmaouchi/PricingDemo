import { describe, expect, it } from "vitest";
import { signedValueClassOf } from "./signedValueClass";

describe("signed value class", () => {
  it("colours a gain and a loss, and nothing for zero, a missing value or NaN", () => {
    expect(signedValueClassOf(0.5)).toBe("pnl-gain");
    expect(signedValueClassOf(-0.5)).toBe("pnl-loss");
    expect(signedValueClassOf(0)).toBeUndefined();
    expect(signedValueClassOf(null)).toBeUndefined();
    expect(signedValueClassOf(Number.NaN)).toBeUndefined();
  });
});
