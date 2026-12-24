import { type EconomicCalendar, eventsAheadOf, eventToAnnounce, venueNewsPathOf } from "./marketNews";

const now = Date.UTC(2026, 11, 24, 12);
const at = (hours: number) => new Date(now + hours * 3_600_000).toISOString();
const calendarOf = (...hours: number[]): EconomicCalendar => ({
  events: hours.map((ahead) => ({ kind: "Inflation", scheduledAt: at(ahead), source: "bureau-of-labor-statistics" })),
  unavailableKinds: [],
});

describe("market news", () => {
  it("leaves out an event once its time has come", () => {
    expect(eventsAheadOf(calendarOf(-1, 0, 1), now).map((event) => event.scheduledAt)).toEqual([at(1)]);
    expect(eventsAheadOf(undefined, now)).toEqual([]);
  });

  it("announces the nearest event within a day, and none further away", () => {
    expect(eventToAnnounce(calendarOf(-1, 5, 6), now)?.scheduledAt).toBe(at(5));
    expect(eventToAnnounce(calendarOf(24), now)?.scheduledAt).toBe(at(24));
    expect(eventToAnnounce(calendarOf(24.01), now)).toBeNull();
    expect(eventToAnnounce(undefined, now)).toBeNull();
  });

  it("asks the announcements of one underlying or of all", () => {
    expect(venueNewsPathOf("BTC")).toBe("/api/market-news/venue-announcements?days=7&underlying=BTC");
    expect(venueNewsPathOf(null)).toBe("/api/market-news/venue-announcements?days=7");
  });
});
