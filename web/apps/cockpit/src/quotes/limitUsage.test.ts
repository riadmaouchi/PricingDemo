import type { DeskQuotingMessage } from "@pricing/desk-kit/quotes/quoteStreams";
import { describe, expect, it } from "vitest";
import { limitKeyOf, limitsRisenOf, limitUsageOf, limitUsagesOf } from "./limitUsage";

const desk: DeskQuotingMessage = {
  IsHalted: false,
  HaltedAtUnixMilliseconds: null,
  HaltedBy: null,
  Reason: null,
  Exposure: [
    { UnderlyingSymbol: "ETH", DollarDelta: "1000000", VegaPerVolatilityPoint: "10" },
    { UnderlyingSymbol: "BTC", DollarDelta: "-4500000", VegaPerVolatilityPoint: "-200" },
  ],
  NetVegaPerVolatilityPoint: "-260000",
  MaximumNetDollarDeltaPerUnderlying: "5000000",
  MaximumNetVegaPerVolatilityPoint: "250000",
  WorstStressLoss: "4200000",
  MaximumStressLoss: "5000000",
  AbsenceHaltAtUnixMilliseconds: null,
  Hedges: null,
};

describe("risk strip", () => {
  it("measures each limit on the size of what the desk holds, long or short", () => {
    expect(limitUsageOf(-4_000_000, 5_000_000)).toEqual({ share: 0.8, level: "close" });
    expect(limitUsageOf(3_999_999, 5_000_000).level).toBe("comfortable");
    expect(limitUsageOf(5_000_000, 5_000_000).level).toBe("beyond");
    expect(limitUsageOf(10, 0)).toEqual({ share: 0, level: "comfortable" });
  });

  it("lists the underlyings closest to their delta limit first, then the net vega and the worst stress loss", () => {
    const usages = limitUsagesOf(desk);

    expect(usages.map((usage) => [usage.underlyingSymbol, usage.level])).toEqual([
      ["BTC", "close"],
      ["ETH", "comfortable"],
      [null, "beyond"],
      [null, "close"],
    ]);
    expect(usages[0]).toMatchObject({ held: -4_500_000, limit: 5_000_000, share: 0.9 });
    expect(usages[2]).toMatchObject({ label: "netVega", held: -260_000, limit: 250_000 });
    expect(usages[3]).toMatchObject({ label: "stressLoss", held: 4_200_000, limit: 5_000_000, share: 0.84 });
  });
});

describe("limits that rise", () => {
  const usage = (underlyingSymbol: string | null, level: "comfortable" | "close" | "beyond") => ({
    label: underlyingSymbol === null ? ("netVega" as const) : ("delta" as const),
    underlyingSymbol,
    held: 0,
    limit: 1,
    share: 0,
    level,
  });

  it("names a limit whose level rose since the last reading, never one that stayed or fell", () => {
    const previous = new Map([
      ["BTC", "comfortable" as const],
      ["ETH", "close" as const],
      ["netVega", "beyond" as const],
    ]);

    const risen = limitsRisenOf(previous, [
      usage("BTC", "close"),
      usage("ETH", "close"),
      usage(null, "close"),
      usage("SOL", "beyond"),
    ]);

    expect(risen.map(limitKeyOf)).toEqual(["BTC", "SOL"]);
  });
});
