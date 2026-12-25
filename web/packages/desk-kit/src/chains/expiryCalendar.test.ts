import { formattersFor } from "../i18n/deskLanguage";
import {
  daysToExpiry,
  describeExpiry,
  expiresAt,
  expiryCountdownOf,
  expiryTimeOf,
  isStillTrading,
  nearestTradingExpiry,
  tradingAndExpired,
} from "./expiryCalendar";

describe("daysToExpiry", () => {
  const novemberTwentyFifthNoon = Date.parse("2026-11-25T12:00:00Z");

  it("counts the started days left until the 08:00 UTC expiry cutoff", () => {
    expect(daysToExpiry("BTC", "2026-11-27", novemberTwentyFifthNoon)).toBe(2);
    expect(daysToExpiry("BTC", "2026-11-26", novemberTwentyFifthNoon)).toBe(1);
  });

  it("never goes below zero once the expiry cutoff has passed", () => {
    expect(daysToExpiry("BTC", "2026-11-25", novemberTwentyFifthNoon)).toBe(0);
    expect(daysToExpiry("BTC", "2026-11-01", novemberTwentyFifthNoon)).toBe(0);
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
    expect(isStillTrading("BTC", "2026-12-24", morningOfChristmasEve)).toBe(true);
    expect(isStillTrading("BTC", "2026-12-24", Date.UTC(2026, 11, 24, 8, 0))).toBe(false);
  });

  it("opens the first expiry not yet expired", () => {
    expect(nearestTradingExpiry("BTC", ["2026-12-24", "2026-12-25"], morningOfChristmasEve)).toBe("2026-12-24");
    expect(nearestTradingExpiry("BTC", ["2026-12-24", "2026-12-25"], afternoonOfChristmasEve)).toBe("2026-12-25");
  });

  it("falls back to the first listed expiry when every one has expired, and to nothing without listing", () => {
    expect(nearestTradingExpiry("BTC", ["2026-12-24"], afternoonOfChristmasEve)).toBe("2026-12-24");
    expect(nearestTradingExpiry("BTC", [], afternoonOfChristmasEve)).toBeUndefined();
  });

  it("tells an expired chain from one expiring today before its cutoff and from one days away", () => {
    const morning = Date.UTC(2026, 10, 28, 6, 0);
    const afternoon = Date.UTC(2026, 10, 28, 16, 0);

    expect(expiryCountdownOf("BTC", "2026-11-28", morning)).toEqual({ kind: "today" });
    expect(expiryCountdownOf("BTC", "2026-11-28", afternoon)).toEqual({ kind: "expired" });
    expect(expiryCountdownOf("BTC", "2026-11-27", afternoon)).toEqual({ kind: "expired" });
    expect(expiryCountdownOf("BTC", "2026-11-29", afternoon)).toEqual({ kind: "days", days: 1 });
    expect(expiryCountdownOf("BTC", "2026-12-25", afternoon)).toEqual({ kind: "days", days: 27 });
  });

  it("separates the expiries still trading from the expired ones, keeping their order", () => {
    expect(
      tradingAndExpired("BTC", ["2026-11-27", "2026-11-28", "2026-11-29", "2026-12-25"], Date.UTC(2026, 10, 28, 16, 0)),
    ).toEqual({
      trading: ["2026-11-29", "2026-12-25"],
      expired: ["2026-11-27", "2026-11-28"],
    });
  });
});

describe("the expiry time of a product", () => {
  it("is 08:00 UTC all year for crypto options", () => {
    expect(expiresAt("BTC", "2026-12-25")).toBe(Date.UTC(2026, 11, 25, 8));
    expect(expiresAt("ETH", "2027-06-25")).toBe(Date.UTC(2027, 5, 25, 8));
    expect(expiryTimeOf("BTC", "2026-12-25")).toBe("08:00");
  });

  it("is the close of New York for the S&P 500, which moves with daylight saving", () => {
    expect(expiresAt("SPX", "2027-03-12")).toBe(Date.UTC(2027, 2, 12, 21));
    expect(expiresAt("SPX", "2027-03-19")).toBe(Date.UTC(2027, 2, 19, 20));
    expect(expiryTimeOf("SPX", "2027-03-19")).toBe("20:00");
  });

  it("is the early close of New York on a short day", () => {
    expect(expiryTimeOf("SPX", "2026-12-24")).toBe("18:00");
    expect(expiryTimeOf("BTC", "2026-12-24")).toBe("08:00");
  });

  it("keeps an index expiry trading after the crypto one of the same day", () => {
    const afternoon = Date.UTC(2026, 11, 18, 15);

    expect(isStillTrading("SPX", "2026-12-18", afternoon)).toBe(true);
    expect(isStillTrading("BTC", "2026-12-18", afternoon)).toBe(false);
    expect(expiryCountdownOf("SPX", "2026-12-18", afternoon)).toEqual({ kind: "today" });
    expect(expiryCountdownOf("SPX", "2026-12-18", Date.UTC(2026, 11, 18, 21))).toEqual({ kind: "expired" });
  });

  it("never fails on a date it cannot read", () => {
    expect(isStillTrading("SPX", "", 0)).toBe(false);
  });
});
