import { describe, expect, it } from "vitest";
import { signOf } from "./amountSign";

describe("the sign of an amount", () => {
  it("tells a gain, a loss and nothing, an unknown amount being neither a gain nor a loss", () => {
    expect([0.01, -0.01, 0, -0, Number.NaN].map(signOf)).toEqual(["positive", "negative", "flat", "flat", "flat"]);
  });
});
