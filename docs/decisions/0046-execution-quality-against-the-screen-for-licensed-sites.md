# 0046 — Execution quality against the screen, shown to licensed sites only

**Context.** A client could see on its receipt the price of a trade against the screen mid at that instant, but nothing over time: the screen mid was never archived, so no report could be made later. The screen is the venues' market data, which a client site may show only when it is licensed for it (`ClientSite:ShowsVenueQuotes`, `docs/feed-licences-2026-12-17.md`). The maintainer chose to archive the screen mid with each trade and to show the report on licensed sites only (21 December 2026).

**Decision.**
- When a request settles, its event carries the screen mid of the package at the trade (`QuoteRequestSettled.ScreenMidAtTrade`, `Trade.ScreenMidOf`: the legs' screen mids by ratio and direction, none unless every leg had a two-sided screen). Request history keeps it (`screen_mid_at_trade`, a nullable column added by an expanding migration).
- `GET /v1/requests/mine` returns it only when the request says the venues' screen may be shown (`X-Venue-Quotes-Shown: true`, `VenueQuotesLicence`). The gateway sets that header on every proxied call from what its site may show (the cockpit always, a client site when licensed) and removes whatever the browser sent (`VenueQuotesForwarding`), so a client cannot grant it to itself and an unlicensed site never receives the mid, not even hidden.
- The activity of a client shows, over the last 7 and 30 days, its trades, what it saved or paid against the mid (buying below it or selling above it saves) and the share at the mid or better (`executionReport.ts`); nothing where no trade carries a mid.

**Consequences.**
- Trades archived before this change have no mid and stay out of the report.
- Request history learns nothing of licences: it trusts the header, which only the gateway can set since the API is reached through it alone.
- The same header can later gate any other screen data an API returns.
