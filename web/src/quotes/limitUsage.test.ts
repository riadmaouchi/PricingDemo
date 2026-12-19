import { describe, expect, it } from "vitest";
import { limitUsageOf, limitUsagesOf } from "./limitUsage";
import type { DeskQuotingMessage } from "./quoteStreams";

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
};

describe("risk strip", () => {
  it("measures each limit on the size of what the desk holds, long or short", () => {
    expect(limitUsageOf(-4_000_000, 5_000_000)).toEqual({ share: 0.8, level: "close" });
    expect(limitUsageOf(3_999_999, 5_000_000).level).toBe("comfortable");
    expect(limitUsageOf(5_000_000, 5_000_000).level).toBe("beyond");
    expect(limitUsageOf(10, 0)).toEqual({ share: 0, level: "comfortable" });
  });

  it("lists the underlyings closest to their delta limit first, then the net vega", () => {
    const usages = limitUsagesOf(desk);

    expect(usages.map((usage) => [usage.underlyingSymbol, usage.level])).toEqual([
      ["BTC", "close"],
      ["ETH", "comfortable"],
      [null, "beyond"],
    ]);
    expect(usages[0]).toMatchObject({ held: -4_500_000, limit: 5_000_000, share: 0.9 });
    expect(usages[2]).toMatchObject({ label: "netVega", held: -260_000, limit: 250_000 });
  });
});
