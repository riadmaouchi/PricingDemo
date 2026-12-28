import { describe, expect, it } from "vitest";
import {
  alertsReachedBy,
  type DeskReadings,
  markedReached,
  type PersonalAlert,
  readPersonalAlerts,
  thirtyDayVolatilityOf,
  watchedUnderlyingsOf,
} from "./alertRules";

const alertOf = (overrides: Partial<PersonalAlert> = {}): PersonalAlert => ({
  id: "a",
  measure: "spot",
  underlyingSymbol: "BTC",
  direction: "above",
  level: 60_000,
  reachedAt: null,
  ...overrides,
});

const readingsOf = (
  spot: number | null,
  volatility: number | null = null,
  highestLimitShare: number | null = null,
): DeskReadings => ({ markets: new Map([["BTC", { spot, volatility }]]), highestLimitShare });

describe("personal alerts", () => {
  it.each([
    ["above", 59_999, false],
    ["above", 60_000, true],
    ["above", 60_001, true],
    ["below", 60_001, false],
    ["below", 60_000, true],
    ["below", 59_999, true],
  ] as const)("a level crossed %s at %d is reached: %s", (direction, spot, isReached) => {
    expect(alertsReachedBy([alertOf({ direction })], readingsOf(spot))).toHaveLength(isReached ? 1 : 0);
  });

  it("reads the measure of each alert and stays silent without a reading or once reached", () => {
    const volatility = alertOf({ id: "v", measure: "volatility", level: 0.5 });
    const limit = alertOf({ id: "l", measure: "limit", underlyingSymbol: null, level: 0.6 });
    const alerts = [alertOf(), volatility, limit, alertOf({ id: "eth", underlyingSymbol: "ETH", level: 1 })];

    expect(alertsReachedBy(alerts, readingsOf(null, 0.55, 0.7)).map((alert) => alert.id)).toEqual(["v", "l"]);
    expect(alertsReachedBy(alerts, readingsOf(null))).toEqual([]);
    expect(alertsReachedBy([alertOf({ reachedAt: 5 })], readingsOf(70_000))).toEqual([]);
  });

  it("marks only the alerts reached and no longer watches their market", () => {
    const eth = alertOf({ id: "b", underlyingSymbol: "ETH" });
    const marked = markedReached([alertOf(), eth], [alertOf()], 42);

    expect(marked).toEqual([alertOf({ reachedAt: 42 }), eth]);
    expect(watchedUnderlyingsOf(marked)).toEqual(["ETH"]);
    expect(watchedUnderlyingsOf([eth, alertOf(), alertOf({ id: "c" })])).toEqual(["BTC", "ETH"]);
    expect(watchedUnderlyingsOf([alertOf({ measure: "limit", underlyingSymbol: null })])).toEqual([]);
  });

  it("reads back what it stored and drops what is not an alert", () => {
    const kept = [alertOf(), alertOf({ measure: "limit", underlyingSymbol: null, reachedAt: 3 })];
    const broken = [
      null,
      "x",
      { ...alertOf(), id: 1 },
      { ...alertOf(), measure: "gamma" },
      { ...alertOf(), direction: "beside" },
      { ...alertOf(), level: "60000" },
      { ...alertOf(), underlyingSymbol: null },
      { ...alertOf(), measure: "limit" },
      { ...alertOf(), reachedAt: "now" },
    ];

    expect(readPersonalAlerts(JSON.stringify([...broken, ...kept]))).toEqual(kept);
    expect(readPersonalAlerts(JSON.stringify(Array.from({ length: 21 }, () => alertOf())))).toHaveLength(20);
    expect(readPersonalAlerts(null)).toEqual([]);
    expect(readPersonalAlerts("{}")).toEqual([]);
    expect(readPersonalAlerts("not json")).toEqual([]);
  });

  it("interpolates the total variance at thirty days, or takes the nearest expiry quoted", () => {
    const point = (days: number, volatility: number) => ({
      YearsToExpiry: days / 365,
      AtTheMoneyVolatility: volatility,
    });

    expect(thirtyDayVolatilityOf([point(60, 0.6), point(15, 0.4)])).toBeCloseTo(
      Math.sqrt((0.16 * 15 + (15 / 45) * (0.36 * 60 - 0.16 * 15)) / 30),
      10,
    );
    expect(thirtyDayVolatilityOf([point(30, 0.5), point(7, 0.9)])).toBeCloseTo(0.5, 10);
    expect(thirtyDayVolatilityOf([point(7, 0.9), point(14, 0.7)])).toBe(0.7);
    expect(thirtyDayVolatilityOf([point(90, 0.4), point(60, 0.6)])).toBe(0.6);
    expect(thirtyDayVolatilityOf([point(0, 0.5), point(9, 0)])).toBeNull();
  });
});
