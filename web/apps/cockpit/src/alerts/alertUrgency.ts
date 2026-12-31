import { nextOpeningOf } from "@pricing/desk-kit/chains/tradingSession";
import type { VenueHealthMessage } from "@pricing/desk-kit/desk/venueHealth";
import type { EconomicEvent } from "../news/marketNews";

export const alertSeverities = ["urgent", "watch", "coming"] as const;

export type AlertSeverity = (typeof alertSeverities)[number];

export type AlertSource = "limits" | "pegs" | "prices" | "events" | "requests" | "personal";

export type DeskAlert = {
  key: string;
  source: AlertSource;
  severity: AlertSeverity;
  text: string;
  action: string;
  href: string;
  requestId?: string;
};

export type KnownAlerts = ReadonlyMap<AlertSource, ReadonlyMap<string, AlertSeverity>>;

export type VenueReading = { underlyingSymbol: string; health: readonly VenueHealthMessage[] };

const millisecondsPerMinute = 60_000;
const silentSpotAfterMilliseconds = millisecondsPerMinute;
const silentOptionsAfterMilliseconds = 2 * millisecondsPerMinute;
const eventAnnouncedAheadInMilliseconds = 60 * millisecondsPerMinute;
const eventImminentInMilliseconds = 10 * millisecondsPerMinute;

const sourcesAnnouncedByTheirOwnScreen: ReadonlySet<AlertSource> = new Set(["requests", "personal"]);

const urgencyOf = (severity: AlertSeverity) => alertSeverities.length - alertSeverities.indexOf(severity);

export function byUrgency(alerts: readonly DeskAlert[]): DeskAlert[] {
  return alerts.toSorted((left, right) => urgencyOf(right.severity) - urgencyOf(left.severity));
}

export function knownAlertsOf(
  known: KnownAlerts,
  alerts: readonly DeskAlert[],
  sourcesRead: readonly AlertSource[],
): KnownAlerts {
  const next = new Map(known);
  for (const source of sourcesRead) {
    next.set(
      source,
      new Map(alerts.filter((alert) => alert.source === source).map((alert) => [alert.key, alert.severity])),
    );
  }
  return next;
}

export function alertsToAnnounce(known: KnownAlerts, alerts: readonly DeskAlert[]): DeskAlert[] {
  return alerts.filter((alert) => {
    const heldBefore = known.get(alert.source);
    if (heldBefore === undefined || sourcesAnnouncedByTheirOwnScreen.has(alert.source)) {
      return false;
    }
    const before = heldBefore.get(alert.key);
    return before === undefined || urgencyOf(alert.severity) > urgencyOf(before);
  });
}

export function underlyingsWithoutAPrice(readings: readonly VenueReading[], now: number): string[] {
  return readings
    .filter(
      ({ underlyingSymbol, health }) =>
        nextOpeningOf(underlyingSymbol, now) === null && !health.some((venue) => venue.IsSpotFresh),
    )
    .map((reading) => reading.underlyingSymbol);
}

const isSilent = (isFresh: boolean, quotedAt: number | null, now: number, after: number) =>
  !isFresh && quotedAt !== null && now - quotedAt > after;

export function silentVenuesOf(
  readings: readonly VenueReading[],
  now: number,
): { venue: string; underlyings: string[] }[] {
  const silent = new Map<string, string[]>();
  for (const { underlyingSymbol, health } of readings) {
    if (nextOpeningOf(underlyingSymbol, now) !== null) {
      continue;
    }
    for (const venue of health) {
      if (
        isSilent(venue.IsSpotFresh, venue.SpotQuotedAtUnixMilliseconds, now, silentSpotAfterMilliseconds) ||
        isSilent(venue.AreOptionsFresh, venue.OptionsQuotedAtUnixMilliseconds, now, silentOptionsAfterMilliseconds)
      ) {
        silent.set(venue.Venue, [...(silent.get(venue.Venue) ?? []), underlyingSymbol]);
      }
    }
  }
  return [...silent].map(([venue, underlyings]) => ({ venue, underlyings }));
}

export function eventsAbout(
  events: readonly EconomicEvent[],
  now: number,
): { event: EconomicEvent; at: number; severity: AlertSeverity }[] {
  return events.flatMap((event) => {
    const at = Date.parse(event.scheduledAt);
    const wait = at - now;
    if (wait <= 0 || wait > eventAnnouncedAheadInMilliseconds) {
      return [];
    }
    return [{ event, at, severity: wait <= eventImminentInMilliseconds ? ("watch" as const) : ("coming" as const) }];
  });
}
