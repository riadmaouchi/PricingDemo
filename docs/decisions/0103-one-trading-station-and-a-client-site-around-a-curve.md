# 0103 — One trading station, and a client site around a curve

**Status.** Accepted on 30 December 2026.

**Context.** The cockpit grew one view at a time: chain, requests, positions, sheets, parameters. To answer one request, a trader goes from one view to another, and the volatility is changed far from the price it makes. Two layouts of a single station were tried as interactive mock-ups on five situations: one request, a package of four options, three requests at once, a market shock, and an expiry two hours away.

- **A.** Requests on the left; smile, chain, then positions, hedges or the pricing sheet in the centre; the ticket on the right.
- **B.** Requests in a strip at the top; the ticket in the centre, between the smile and the chain; the sheet across the whole width at the bottom.

For the client site, a first mock-up made of form fields and cards was refused for its looks. Three directions followed: a curve on which the client aims at a price, a sentence to complete, and a dark trading application.

**Decision for the cockpit.** Layout A, on a reference screen of 1440 pixels.

- The risk of the desk and the halt stay on one line above the three columns.
- Choosing a request brings the smile, the chain and the positions to its options. Without a request, the ticket prices what the trader picks in the chain.
- A price is shown in volatility points first, in dollars or in units of the underlying in one click.
- The volatility is set in the ticket, next to the price it makes: for this request only, or for the whole desk, with the new price and the number of open requests it touches shown before it is applied.
- After a trade, the ticket proposes the hedge of its delta. Nothing is hedged without a click.
- The pricing sheet keeps its look and its gestures of a spreadsheet, and the personal workspaces stay.
- A trader sees every underlying and may filter.

**Decision for the client site.** The curve.

- One chart shows the past price, the range the market finds likely until the expiry, and, on the expiry itself, what the client gains or loses at each price.
- In simple mode the client drags the price they expect along the expiry, with the pointer or the arrow keys, and chooses an expiry and a budget. Three ways to trade that idea follow, explained without advice.
- In expert mode the same chart stands above the whole chain, where each price is a button that says buy or sell; on a phone, calls and puts are shown one at a time.
- The ticket stays on the right, dark on a light page, and below the chart on a phone: what is paid, the gain at the price expected, the largest loss, the break-even and the chances the market gives.
- The colours and the typeface stay those of the [brand](../../branding/brand-guidelines.md); the simple mode can be switched off for professional clients.

**Consequences.**

- The station is delivered in several changes, behind a setting. The present views stay until the trader who asked for it has validated the station, then they are removed.
- A long queue of requests stays readable, which the strip of layout B did not allow, and the ticket never moves. The sheet has less width than in layout B, so it can also be opened full screen.
- The number of gestures to answer a request, the smoothness, the accessibility and the size of the pages are measured before and after. No budget is relaxed for the redesign.

**Update (30 December 2026).** The ticket of the client site is no longer dark in every theme: seen on the live market, a black panel on the day theme read as a style that ignores the theme. It follows the theme the client chose, and a test refuses a component that keeps a theme for itself.
