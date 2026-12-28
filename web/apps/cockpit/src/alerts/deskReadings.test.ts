import { optionChainConnection } from "@pricing/desk-kit/chains/optionChainHub";
import { afterEach, describe, expect, it, vi } from "vitest";
import { readMarketOf } from "./deskReadings";

function answering(structure: unknown) {
  const invoke = vi.fn(async (method: string, _underlying: string) =>
    method === "DescribeSpotHistory" ? { Spot: 61_000 } : structure,
  );
  vi.spyOn(optionChainConnection, "connected").mockResolvedValue({ invoke } as never);
  return invoke;
}

describe("market read for the personal alerts", () => {
  afterEach(() => vi.restoreAllMocks());

  it("reads the composite spot and the thirty-day volatility of the underlying", async () => {
    const invoke = answering({ Points: [{ YearsToExpiry: 30 / 365, AtTheMoneyVolatility: 0.45 }] });

    const reading = await readMarketOf("BTC");

    expect(reading.spot).toBe(61_000);
    expect(reading.volatility).toBeCloseTo(0.45, 10);
    expect(invoke.mock.calls.map(([, underlying]) => underlying)).toEqual(["BTC", "BTC"]);
  });

  it("has no volatility while the surface is missing", async () => {
    answering(null);

    expect(await readMarketOf("BTC")).toEqual({ spot: 61_000, volatility: null });
  });
});
