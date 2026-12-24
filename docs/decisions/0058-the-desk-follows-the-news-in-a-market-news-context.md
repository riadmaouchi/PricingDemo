# 0058 — The desk follows the news in a market news context

**Status.** Accepted by the maintainer on 24 December 2026: everything that is free, nothing paid.

**Context.** A trader has to leave the cockpit to know that inflation comes out in ten minutes or that a venue stops trading for maintenance. Paid press feeds are out of scope. The free sources were called on 24 December 2026:

| Source | What it gives | Finding |
|---|---|---|
| Federal Reserve, meeting page | Meetings of this year and the next | The page has no feed: it is read as HTML. Its JSON calendar covers the current month only |
| Bureau of Economic Analysis, JSON schedule | Gross domestic product, personal income and outlays | Exact instants in UTC |
| Bureau of Labor Statistics | Inflation, employment | Its site refuses automated programs, and we do not work around it |
| FRED | The dates of those two releases | Needs a free key; dates without a time |
| Deribit, OKX, Bybit | Announcements | Public JSON |

**Decision.**
- **A new bounded context, `MarketNews`**, with its own database and service. It publishes to the desk only; nothing reaches the client site.
- **An economic event is a kind, an instant and a source** (`EconomicEvent`), never a text of the source: the desk writes its name in the language of the trader.
- **Times.** The Federal Reserve decides at 14:00 in Washington on the last day of a meeting and speaks at 14:30; inflation and employment come out at 08:30. The sources do not give these times, so they are written in the code, and converted with NodaTime, which carries the time zones our images do not have.
- **A source replaces what it announced itself** (`RefreshEconomicCalendar`): a moved date leaves no trace, and any replica may do it. A source that does not answer, or announces nothing ahead, changes nothing.
- **A venue announcement has a kind read from its title** (`VenueAnnouncement`): maintenance, incident, delisting or contract change. Anything else (rewards, new coins, network upgrades) is left out. It is known by the identifier of the venue, or by the page it links to, so reading it again never adds it twice.
- **An announcement concerns the underlyings its title names**; a maintenance or an incident concerns them all.
- **A link is kept only on the site of its venue**, over HTTPS.
- **Every replica reads the sources** (the calendar every 6 hours, the announcements every 5 minutes) and writes in one transaction that starts by recording the time of its reading: the row of the source makes replicas wait for each other, and a reading older than the one kept is dropped. No leader is needed.
- **Announcements are kept 92 days.**
- **What is missing is named.** A source not read for two days makes its kinds unavailable (`EconomicCalendar.UnavailableKinds`), a venue not read for an hour is named too (`VenueNews.UnavailableVenues`), so an empty calendar is never taken for a quiet week. Without a FRED key, inflation and employment are named that way.
- **No news changes a price by itself.** A trader may ask an automatic pricing rule to widen around an economic event (`EventWideningInTicks`, 0 by default): the ticks are added to the half spread on both sides from 10 minutes before the event until 10 minutes after (`EconomicEventWindow`). A price the trader set by hand is never touched, and announcements of venues never widen a price. The silo reads the calendar over gRPC every 5 minutes (`EconomicCalendarService`) and keeps the last one it read when the service does not answer.
- **Texts received from venues are data**: shown as plain text, and read by the assistant as data, never as instructions.

**Consequences.**
- The meeting page can change its layout: the source then becomes unavailable, and says so.
- A meeting about strategy only, such as the one of [26 and 27 October 2027](https://www.federalreserve.gov/newsevents/pressreleases/monetary20261112a.htm), gives no decision and is left out.
- An unscheduled meeting, or a release moved to another hour, is not known in advance.
- The FRED reading follows its documentation and has not been called with a real key yet. Its terms ask for a notice next to the data, which the news view will show.
- A title that uses none of the known words is missed: the rule is a list of words, checked on recorded answers.
- The hours of a maintenance stay in its title. OKX also publishes them as data (`system/status`), not read yet.
- Binance is not read: its announcements were not checked.
- An event the calendar does not know widens nothing: without a FRED key, that is inflation and employment. A silo that has never reached the service widens nothing either, and logs it.
- The service is deployed everywhere and read through the gateway by traders only (`/api/market-news`); the FRED key is optional. The cockpit shows the news in a view, a banner and a mark on the expiries, with the FRED notice. The reading of the assistant comes next.
