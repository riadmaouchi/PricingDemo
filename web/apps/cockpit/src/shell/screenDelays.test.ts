import { describe, expect, it } from "vitest";
import { gatewayClockLead, screenDelaysOf } from "./screenDelays";

const board = {
  UnderlyingSymbol: "BTC",
  ExpiryDate: "2026-12-25",
  ValuedAtUnixMilliseconds: 10_000,
  SpotQuotedAtUnixMilliseconds: 9_000,
};

describe("delays up to the screen", () => {
  it("run from the spot of the venue and from the valuation of the engine", () => {
    const shown = { ...board, ValuedAtUnixMilliseconds: 12_000, SpotQuotedAtUnixMilliseconds: 11_800 };

    expect(screenDelaysOf(board, shown, 12_250)).toEqual([
      { since: "spot", seconds: 0.45 },
      { since: "valuation", seconds: 0.25 },
    ]);
  });

  it("count only what is new: a spot that has not moved is not late", () => {
    expect(screenDelaysOf(board, { ...board, ValuedAtUnixMilliseconds: 12_000 }, 12_100)).toEqual([
      { since: "valuation", seconds: 0.1 },
    ]);
    expect(screenDelaysOf(board, board, 12_100)).toEqual([]);
  });

  it("start with the second board of a chain, the first one being as old as its last valuation", () => {
    const shown = { ...board, ValuedAtUnixMilliseconds: 12_000, SpotQuotedAtUnixMilliseconds: 11_800 };

    expect(screenDelaysOf(null, shown, 12_100)).toEqual([]);
    expect(screenDelaysOf({ ...board, UnderlyingSymbol: "ETH" }, shown, 12_100)).toEqual([]);
    expect(screenDelaysOf({ ...board, ExpiryDate: "2027-01-29" }, shown, 12_100)).toEqual([]);
  });

  it("are never negative when the clock correction is a little too large", () => {
    expect(screenDelaysOf(board, { ...board, ValuedAtUnixMilliseconds: 12_000 }, 11_990)).toEqual([
      { since: "valuation", seconds: 0 },
    ]);
  });
});

describe("lead of the clock of the gateway", () => {
  it("is read in the middle of the shortest of three round trips", async () => {
    let now = 1_000;
    const roundTrips = [
      { milliseconds: 400, gatewayTime: 6_390 },
      { milliseconds: 20, gatewayTime: 6_410 },
      { milliseconds: 200, gatewayTime: 6_610 },
    ];
    const readGatewayTime = async () => {
      const trip = roundTrips.shift();
      now += trip?.milliseconds ?? 0;
      return trip?.gatewayTime ?? 0;
    };

    expect(await gatewayClockLead(() => now, readGatewayTime)).toBe(5_000);
    expect(roundTrips).toHaveLength(0);
  });
});
