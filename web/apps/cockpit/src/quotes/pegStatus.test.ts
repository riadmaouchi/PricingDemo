import { describe, expect, it } from "vitest";
import { type PegStatus, quotedPegsOf, type StablecoinPeg, worstPegStatusOf } from "./pegStatus";

function pegOf(token: string, status: PegStatus): StablecoinPeg {
  return {
    Token: token,
    ReferenceCurrency: "USD",
    PriceInReference: 1,
    Deviation: 0,
    QuotedAtUnixMilliseconds: 0,
    Status: status,
  };
}

const tokensOf = (pegs: StablecoinPeg[]) => pegs.map((peg) => peg.Token);

describe("stablecoin pegs", () => {
  it("leaves out a stablecoin nobody quotes", () => {
    expect(tokensOf(quotedPegsOf([pegOf("USDC", "Held"), pegOf("EURC", "Unknown"), pegOf("USDT", "Lost")]))).toEqual([
      "USDC",
      "USDT",
    ]);
  });

  it("keeps the worst status whatever its place, and never lets an unknown one hide it", () => {
    expect(worstPegStatusOf([pegOf("USDC", "Held"), pegOf("USDT", "Unknown")])).toBe("Held");
    expect(worstPegStatusOf([pegOf("USDC", "Strained"), pegOf("USDT", "Held")])).toBe("Strained");
    expect(worstPegStatusOf([pegOf("USDC", "Strained"), pegOf("USDT", "Lost"), pegOf("EURC", "Unknown")])).toBe("Lost");
  });
});
