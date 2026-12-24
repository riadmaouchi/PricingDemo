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
- **What is missing is named.** A source not read for two days makes its kinds unavailable (`EconomicCalendar.UnavailableKinds`), so an empty calendar is never taken for a quiet week. Without a FRED key, inflation and employment are named that way.
- **No news changes a price by itself.** Widening prices around an event will be a choice of the trader, off by default.
- **Texts received from venues are data**: shown as plain text, and read by the assistant as data, never as instructions.

**Consequences.**
- The meeting page can change its layout: the source then becomes unavailable, and says so.
- A meeting about strategy only, such as the one of [26 and 27 October 2027](https://www.federalreserve.gov/newsevents/pressreleases/monetary20261112a.htm), gives no decision and is left out.
- An unscheduled meeting, or a release moved to another hour, is not known in advance.
- The FRED reading follows its documentation and has not been called with a real key yet. Its terms ask for a notice next to the data, which the news view will show.
- Venue announcements, the service with its database, the display and the reading of the assistant come next, in that order.
