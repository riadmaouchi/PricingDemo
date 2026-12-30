import { describe, expect, it } from "vitest";
import { nearExpiriesOf, nearExpiryPositionsOf } from "./expiryWatch";
import type { HeldOption } from "./greeksByStrike";
import type { DeskPosition } from "./positionMarks";

const now = Date.parse("2026-12-30T20:00:00Z");
const twelveHours = 12 / (365 * 24);

const held = (strike: number, right: "Call" | "Put", units: number, delta: number, more: Partial<HeldOption> = {}) =>
  ({
    expiryDate: "2026-12-31",
    strike,
    right,
    contracts: units,
    units,
    greeks: { gamma: 0, vega: 0, delta, theta: 0 },
    volatility: 0.5,
    forward: 60_000,
    spot: 60_000,
    yearsLeft: twelveHours,
    ...more,
  }) satisfies HeldOption;

const position = (expiryDate: string, more: Partial<DeskPosition> = {}): DeskPosition => ({
  optionId: `${expiryDate}`,
  underlyingSymbol: "BTC",
  expiryDate,
  strike: 60_000,
  right: "Call",
  netQuantity: 1,
  averageOpenPrice: 0,
  realizedProfitAndLoss: 0,
  tradeCount: 1,
  lastTradedAt: null,
  ...more,
});

describe("positions about to expire", () => {
  it("keeps what is still held and expires within two days, and names the next expiry", () => {
    const { near, nextExpiry } = nearExpiryPositionsOf(
      "BTC",
      [
        position("2027-01-02"),
        position("2027-01-01"),
        position("2026-12-31"),
        position("2026-12-30"),
        position("2026-12-31", { netQuantity: 0 }),
        position("2026-12-31", { underlyingSymbol: "ETH" }),
      ],
      now,
    );

    expect(near.map((held) => held.expiryDate)).toEqual(["2027-01-01", "2026-12-31"]);
    expect(nextExpiry).toBe("2026-12-31");
  });

  it("includes an expiry exactly two days away and names a later one that is not near", () => {
    expect(
      nearExpiryPositionsOf("BTC", [position("2027-01-01")], Date.parse("2026-12-30T08:00:00Z")).near,
    ).toHaveLength(1);
    expect(nearExpiryPositionsOf("BTC", [position("2027-01-01")], Date.parse("2026-12-30T07:59:59Z"))).toEqual({
      near: [],
      nextExpiry: "2027-01-01",
    });
    expect(nearExpiryPositionsOf("BTC", [], now).nextExpiry).toBeNull();
  });
});

describe("what an expiry leaves to hedge", () => {
  it("tells the hours left and the move expected before the expiry", () => {
    const [expiry] = nearExpiriesOf([held(80_000, "Call", 1, 0, { volatility: 2 }), held(61_000, "Call", 1, 0.3)]);

    expect(expiry?.hoursLeft).toBeCloseTo(12, 9);
    expect(expiry?.expectedMove).toBeCloseTo(60_000 * 0.5 * Math.sqrt(twelveHours), 6);
  });

  it("tells what to trade before the expiry for the spot finishing lower, here or higher", () => {
    const [expiry] = nearExpiriesOf([held(60_500, "Call", -10, -3), held(59_500, "Put", -4, 1.2)]);

    expect(expiry?.delta).toBeCloseTo(-1.8, 9);
    expect(expiry?.endings.map(({ moves, deliveredDelta }) => [moves, deliveredDelta])).toEqual([
      [-1, 4],
      [0, 0],
      [1, -10],
    ]);
    const trades = expiry?.endings.map((ending) => ending.toTradeBefore) ?? [];
    expect(trades[0]).toBeCloseTo(-5.8, 9);
    expect(trades[1]).toBeCloseTo(-1.8, 9);
    expect(trades[2]).toBeCloseTo(8.2, 9);
    expect(expiry?.endings[2]?.spot).toBeCloseTo(60_000 + (expiry?.expectedMove ?? 0), 6);
  });

  it("lists the strikes within two expected moves, those within one marked, with the delta that turns there", () => {
    const [expiry] = nearExpiriesOf([
      held(62_000, "Call", -2, -0.1),
      held(60_600, "Call", -10, -3),
      held(60_600, "Put", 4, -2.4),
      held(70_000, "Call", 5, 0),
    ]);

    expect(expiry?.strikes.map(({ distance: _, ...strike }) => strike)).toEqual([
      { strike: 60_600, calls: -10, puts: 4, isWithinOneMove: true, deltaWhenCrossedUpwards: -6 },
      { strike: 62_000, calls: -2, puts: 0, isWithinOneMove: false, deltaWhenCrossedUpwards: -2 },
    ]);
    expect(expiry?.strikes[0]?.distance).toBeCloseTo(0.01, 9);
  });

  it("reads each expiry on its own, soonest first", () => {
    const later = held(60_000, "Call", 1, 0.5, { expiryDate: "2027-01-01" });

    expect(
      nearExpiriesOf([later, held(60_000, "Call", 2, 1)]).map(({ expiryDate, delta }) => [expiryDate, delta]),
    ).toEqual([
      ["2026-12-31", 1],
      ["2027-01-01", 0.5],
    ]);
    expect(nearExpiriesOf([])).toEqual([]);
  });
});
