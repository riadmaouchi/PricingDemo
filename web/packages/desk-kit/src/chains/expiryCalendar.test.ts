import { formattersFor } from "../i18n/deskLanguage";
import {
  daysToExpiry,
  describeExpiry,
  expiryCountdownOf,
  isStillTrading,
  lastExpiredDateAt,
  nearestTradingExpiry,
  tradingAndExpired,
} from "./expiryCalendar";

describe("daysToExpiry", () => {
  const novemberTwentyFifthNoon = Date.parse("2026-11-25T12:00:00Z");

  it("counts the started days left until the 08:00 UTC expiry cutoff", () => {
    expect(daysToExpiry("2026-11-27", novemberTwentyFifthNoon)).toBe(2);
    expect(daysToExpiry("2026-11-26", novemberTwentyFifthNoon)).toBe(1);
  });

  it("never goes below zero once the expiry cutoff has passed", () => {
    expect(daysToExpiry("2026-11-25", novemberTwentyFifthNoon)).toBe(0);
    expect(daysToExpiry("2026-11-01", novemberTwentyFifthNoon)).toBe(0);
  });
});

describe("describeExpiry", () => {
  it("formats the expiry date the way French traders read it", () => {
    expect(describeExpiry("2026-12-25", formattersFor("fr").expiry)).toBe("25 déc. 26");
  });
});

describe("nearest trading expiry", () => {
  const morningOfChristmasEve = Date.UTC(2026, 11, 24, 7, 59);
  const afternoonOfChristmasEve = Date.UTC(2026, 11, 24, 14, 0);

  it("keeps an expiry trading until its 08:00 UTC cutoff", () => {
    expect(isStillTrading("2026-12-24", morningOfChristmasEve)).toBe(true);
    expect(isStillTrading("2026-12-24", Date.UTC(2026, 11, 24, 8, 0))).toBe(false);
  });

  it("opens the first expiry not yet expired", () => {
    expect(nearestTradingExpiry(["2026-12-24", "2026-12-25"], morningOfChristmasEve)).toBe("2026-12-24");
    expect(nearestTradingExpiry(["2026-12-24", "2026-12-25"], afternoonOfChristmasEve)).toBe("2026-12-25");
  });

  it("falls back to the first listed expiry when every one has expired, and to nothing without listing", () => {
    expect(nearestTradingExpiry(["2026-12-24"], afternoonOfChristmasEve)).toBe("2026-12-24");
    expect(nearestTradingExpiry([], afternoonOfChristmasEve)).toBeUndefined();
  });

  it("tells an expired chain from one expiring today before its cutoff and from one days away", () => {
    const morning = Date.UTC(2026, 10, 28, 6, 0);
    const afternoon = Date.UTC(2026, 10, 28, 16, 0);

    expect(expiryCountdownOf("2026-11-28", morning)).toEqual({ kind: "today" });
    expect(expiryCountdownOf("2026-11-28", afternoon)).toEqual({ kind: "expired" });
    expect(expiryCountdownOf("2026-11-27", afternoon)).toEqual({ kind: "expired" });
    expect(expiryCountdownOf("2026-11-29", afternoon)).toEqual({ kind: "days", days: 1 });
    expect(expiryCountdownOf("2026-12-25", afternoon)).toEqual({ kind: "days", days: 27 });
  });

  it("separates the expiries still trading from the expired ones, keeping their order", () => {
    expect(
      tradingAndExpired(["2026-11-27", "2026-11-28", "2026-11-29", "2026-12-25"], Date.UTC(2026, 10, 28, 16, 0)),
    ).toEqual({
      trading: ["2026-11-29", "2026-12-25"],
      expired: ["2026-11-27", "2026-11-28"],
    });
  });

  it("names the last expiry date whose 08:00 UTC cutoff has passed", () => {
    expect(lastExpiredDateAt(Date.UTC(2026, 10, 28, 7, 59))).toBe("2026-11-27");
    expect(lastExpiredDateAt(Date.UTC(2026, 10, 28, 8, 0))).toBe("2026-11-28");
    expect(lastExpiredDateAt(Date.UTC(2026, 10, 29, 0, 30))).toBe("2026-11-28");
  });
});
