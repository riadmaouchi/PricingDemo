import { describe, expect, it } from "vitest";
import { type PegStatus, pegsWorseThan, quotedPegsOf, type StablecoinPeg, worstPegStatusOf } from "./pegStatus";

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

  it("tells the pegs that got worse, not those that stay, recover or are no longer quoted", () => {
    const known = new Map<string, PegStatus>([
      ["USDC", "Held"],
      ["USDT", "Strained"],
      ["EURC", "Lost"],
      ["DAI", "Strained"],
    ]);

    expect(
      tokensOf(
        pegsWorseThan(known, [
          pegOf("USDC", "Strained"),
          pegOf("USDT", "Strained"),
          pegOf("EURC", "Unknown"),
          pegOf("DAI", "Lost"),
          pegOf("NEW", "Lost"),
          pegOf("CALM", "Held"),
        ]),
      ),
    ).toEqual(["USDC", "DAI", "NEW"]);
  });
});
