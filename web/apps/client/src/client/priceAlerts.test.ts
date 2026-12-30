import {
  directionTo,
  mostPriceAlerts,
  type PriceAlert,
  priceAlertsReachedBy,
  readPriceAlerts,
  watchedByPriceAlerts,
} from "./priceAlerts";

const alert = (change: Partial<PriceAlert> = {}): PriceAlert => ({
  id: "alert-1",
  underlyingSymbol: "BTC",
  direction: "above",
  level: 60_000,
  reachedAt: null,
  ...change,
});

describe("price alerts of a client", () => {
  it("are reached at their level, from the side they wait for, on their own market", () => {
    const rise = alert();
    const fall = alert({ id: "alert-2", direction: "below", level: 50_000 });
    const ether = alert({ id: "alert-3", underlyingSymbol: "ETH", level: 1 });
    const alerts = [rise, fall, ether];

    expect(priceAlertsReachedBy(alerts, "BTC", 59_999)).toEqual([]);
    expect(priceAlertsReachedBy(alerts, "BTC", 60_000)).toEqual([rise]);
    expect(priceAlertsReachedBy(alerts, "BTC", 50_001)).toEqual([]);
    expect(priceAlertsReachedBy(alerts, "BTC", 50_000)).toEqual([fall]);
  });

  it("are told once, and never without a price", () => {
    expect(priceAlertsReachedBy([alert({ reachedAt: 1 })], "BTC", 70_000)).toEqual([]);
    expect(priceAlertsReachedBy([alert({ direction: "below" })], "BTC", null)).toEqual([]);
  });

  it("wait for a fall when the level is under the price, for a rise otherwise", () => {
    expect(directionTo(50_000, 60_000)).toBe("below");
    expect(directionTo(60_000, 60_000)).toBe("above");
    expect(directionTo(70_000, 60_000)).toBe("above");
    expect(directionTo(50_000, null)).toBe("above");
  });

  it("watch each market once, and only while an alert waits on it", () => {
    const alerts = [
      alert({ underlyingSymbol: "ETH" }),
      alert(),
      alert({ id: "alert-2" }),
      alert({ underlyingSymbol: "SOL", reachedAt: 1 }),
    ];

    expect(watchedByPriceAlerts(alerts)).toEqual(["BTC", "ETH"]);
  });

  it("are read back as they were kept, whatever else the browser holds", () => {
    const kept = [alert(), alert({ id: "alert-2", direction: "below", reachedAt: 5 })];
    const unreadable = [
      null,
      "BTC",
      { ...alert(), id: 1 },
      { ...alert(), underlyingSymbol: null },
      { ...alert(), direction: "near" },
      { ...alert(), level: "60000" },
      { ...alert(), level: 0 },
      { ...alert(), reachedAt: "now" },
    ];

    expect(readPriceAlerts(JSON.stringify([...unreadable, ...kept]))).toEqual(kept);
    expect(readPriceAlerts(null)).toEqual([]);
    expect(readPriceAlerts("{}")).toEqual([]);
    expect(readPriceAlerts("not json")).toEqual([]);
    expect(readPriceAlerts(JSON.stringify(Array.from({ length: 12 }, () => alert())))).toHaveLength(mostPriceAlerts);
  });
});
