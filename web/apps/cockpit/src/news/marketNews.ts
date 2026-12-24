import { readFromGateway } from "@pricing/desk-kit/gateway/gatewayRequests";
import { queryOptions } from "@tanstack/react-query";

export type EconomicEventKind =
  | "CentralBankDecision"
  | "CentralBankPressConference"
  | "Inflation"
  | "Employment"
  | "GrossDomesticProduct"
  | "ConsumerSpending";

export type EconomicEvent = { kind: EconomicEventKind; scheduledAt: string; source: string };
export type EconomicCalendar = { events: EconomicEvent[]; unavailableKinds: EconomicEventKind[] };

export type VenueAnnouncementKind = "Maintenance" | "Incident" | "Delisting" | "ContractChange";
export type VenueAnnouncement = {
  venue: string;
  kind: VenueAnnouncementKind;
  title: string;
  link: string | null;
  publishedAt: string;
};
export type VenueNews = { announcements: VenueAnnouncement[]; unavailableVenues: string[] };

const calendarHorizonInDays = 92;
const announcementsPeriodInDays = 7;
const calendarRefreshInMilliseconds = 300_000;
const announcementsRefreshInMilliseconds = 60_000;
const announcedAheadInMilliseconds = 86_400_000;

export const economicCalendarPath = `/api/market-news/economic-events?days=${calendarHorizonInDays}`;

export function venueNewsPathOf(underlyingSymbol: string | null): string {
  const everyUnderlying = `/api/market-news/venue-announcements?days=${announcementsPeriodInDays}`;
  return underlyingSymbol ? `${everyUnderlying}&underlying=${encodeURIComponent(underlyingSymbol)}` : everyUnderlying;
}

export const economicCalendarQuery = queryOptions({
  queryKey: ["economic-calendar"],
  queryFn: () => readFromGateway<EconomicCalendar>(economicCalendarPath),
  staleTime: calendarRefreshInMilliseconds,
  refetchInterval: calendarRefreshInMilliseconds,
});

export function venueNewsQueryOf(underlyingSymbol: string | null) {
  return queryOptions({
    queryKey: ["venue-news", underlyingSymbol],
    queryFn: () => readFromGateway<VenueNews>(venueNewsPathOf(underlyingSymbol)),
    refetchInterval: announcementsRefreshInMilliseconds,
  });
}

export function eventsAheadOf(calendar: EconomicCalendar | undefined, now: number): EconomicEvent[] {
  return (calendar?.events ?? []).filter((event) => Date.parse(event.scheduledAt) > now);
}

export function eventToAnnounce(calendar: EconomicCalendar | undefined, now: number): EconomicEvent | null {
  return (
    eventsAheadOf(calendar, now).find((event) => Date.parse(event.scheduledAt) - now <= announcedAheadInMilliseconds) ??
    null
  );
}
