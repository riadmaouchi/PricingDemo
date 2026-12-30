import type { VenueHealthMessage } from "@pricing/desk-kit/desk/venueHealth";
import { describe, expect, it } from "vitest";
import {
  type AlertSeverity,
  type AlertSource,
  alertsToAnnounce,
  byUrgency,
  type DeskAlert,
  eventsAbout,
  type KnownAlerts,
  knownAlertsOf,
  silentVenuesOf,
  underlyingsWithoutAPrice,
} from "./alertUrgency";

const now = Date.UTC(2026, 11, 3, 10);
const saturday = Date.UTC(2026, 11, 5, 15);

const alertOf = (key: string, severity: AlertSeverity, source: AlertSource = "limits"): DeskAlert => ({
  key,
  severity,
  source,
  text: key,
  action: "",
  href: "/",
});

const venueOf = (changes: Partial<VenueHealthMessage>, at = now): VenueHealthMessage => ({
  Venue: "deribit",
  SpotPrice: 60_000,
  SpotQuotedAtUnixMilliseconds: at,
  IsSpotFresh: true,
  OptionsQuotedAtUnixMilliseconds: at,
  QuotedExpiries: 4,
  AreOptionsFresh: true,
  ...changes,
});

const keysOf = (alerts: readonly DeskAlert[]) => alerts.map((alert) => alert.key);

describe("the order of the alerts", () => {
  it("puts what presses first and keeps the order given within one severity", () => {
    const sorted = byUrgency([
      alertOf("event", "coming"),
      alertOf("first", "watch"),
      alertOf("beyond", "urgent"),
      alertOf("second", "watch"),
    ]);

    expect(keysOf(sorted)).toEqual(["beyond", "first", "second", "event"]);
  });
});

describe("the alerts to announce", () => {
  const nothingKnown: KnownAlerts = new Map();
  const knownWith = (...alerts: DeskAlert[]) => knownAlertsOf(nothingKnown, alerts, ["limits"]);

  it("says nothing of what a source already held when it was first read", () => {
    expect(alertsToAnnounce(nothingKnown, [alertOf("BTC", "urgent")])).toEqual([]);
  });

  it("tells a new alert and one that gets worse, never one that stays or eases", () => {
    const known = knownWith(alertOf("BTC", "watch"), alertOf("ETH", "watch"), alertOf("SOL", "urgent"));

    expect(
      keysOf(
        alertsToAnnounce(known, [
          alertOf("BTC", "urgent"),
          alertOf("ETH", "watch"),
          alertOf("SOL", "watch"),
          alertOf("XRP", "coming"),
        ]),
      ),
    ).toEqual(["BTC", "XRP"]);
  });

  it("tells again an alert that had gone", () => {
    const gone = knownAlertsOf(knownWith(alertOf("BTC", "watch")), [], ["limits"]);

    expect(keysOf(alertsToAnnounce(gone, [alertOf("BTC", "watch")]))).toEqual(["BTC"]);
  });

  it("keeps what a source said while it is not read again", () => {
    const known = knownWith(alertOf("BTC", "watch"));

    expect(knownAlertsOf(known, [], ["pegs"]).get("limits")?.get("BTC")).toBe("watch");
  });

  it("leaves the requests and the personal alerts to the screens that announce them", () => {
    const known = knownAlertsOf(nothingKnown, [], ["requests", "personal"]);

    expect(alertsToAnnounce(known, [alertOf("r", "urgent", "requests"), alertOf("p", "watch", "personal")])).toEqual(
      [],
    );
  });
});

describe("prices that no longer arrive", () => {
  it("names an underlying without any fresh venue, and none that one venue still quotes", () => {
    const stale = venueOf({ IsSpotFresh: false });
    const readings = [
      { underlyingSymbol: "BTC", health: [stale, venueOf({ Venue: "okx" })] },
      { underlyingSymbol: "ETH", health: [stale] },
      { underlyingSymbol: "SOL", health: [] },
    ];

    expect(underlyingsWithoutAPrice(readings, now)).toEqual(["ETH", "SOL"]);
  });

  it("stays quiet on an index whose exchange is closed", () => {
    const stale = venueOf({ IsSpotFresh: false, SpotQuotedAtUnixMilliseconds: saturday - 86_400_000 });
    const readings = [{ underlyingSymbol: "SPX", health: [stale] }];

    expect(underlyingsWithoutAPrice(readings, saturday)).toEqual([]);
    expect(silentVenuesOf(readings, saturday)).toEqual([]);
  });

  it("names a venue once, with every underlying it went silent on", () => {
    const silentSpot = venueOf({ IsSpotFresh: false, SpotQuotedAtUnixMilliseconds: now - 60_001 });
    const silentOptions = venueOf({ AreOptionsFresh: false, OptionsQuotedAtUnixMilliseconds: now - 120_001 });

    expect(
      silentVenuesOf(
        [
          { underlyingSymbol: "BTC", health: [silentSpot, venueOf({ Venue: "okx" })] },
          { underlyingSymbol: "ETH", health: [silentOptions] },
        ],
        now,
      ),
    ).toEqual([{ venue: "deribit", underlyings: ["BTC", "ETH"] }]);
  });

  it("gives a venue time to come back, and never calls silent one that never spoke", () => {
    const health = [
      venueOf({ IsSpotFresh: false, SpotQuotedAtUnixMilliseconds: now - 60_000 }),
      venueOf({ AreOptionsFresh: false, OptionsQuotedAtUnixMilliseconds: now - 120_000 }),
      venueOf({ IsSpotFresh: false, SpotQuotedAtUnixMilliseconds: null }),
      venueOf({ AreOptionsFresh: false, OptionsQuotedAtUnixMilliseconds: null }),
    ];

    expect(silentVenuesOf([{ underlyingSymbol: "BTC", health }], now)).toEqual([]);
  });
});

describe("economic events", () => {
  const eventIn = (minutes: number) => ({
    kind: "Inflation" as const,
    scheduledAt: new Date(now + minutes * 60_000).toISOString(),
    source: "test",
  });

  it("announces an event an hour ahead, then warns ten minutes before", () => {
    const about = eventsAbout([eventIn(0), eventIn(10), eventIn(11), eventIn(60), eventIn(61)], now);

    expect(about.map(({ at, severity }) => [(at - now) / 60_000, severity])).toEqual([
      [10, "watch"],
      [11, "coming"],
      [60, "coming"],
    ]);
  });
});
