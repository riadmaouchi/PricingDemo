# 0103 — The trading station has three columns

**Status.** Accepted on 30 December 2026 for the cockpit. The look of the client site is chosen apart.

**Context.** The cockpit grew one view at a time: chain, requests, positions, sheets, parameters. To answer one request, a trader goes from one view to another, and the volatility is changed far from the price it makes. Two layouts of a single station were tried as interactive mock-ups on five situations: one request, a package of four options, three requests at once, a market shock, and an expiry two hours away.

- **A.** Requests on the left; smile, chain, then positions, hedges or the pricing sheet in the centre; the ticket on the right.
- **B.** Requests in a strip at the top; the ticket in the centre, between the smile and the chain; the sheet across the whole width at the bottom.

**Decision.** Layout A, on a reference screen of 1440 pixels.

- The risk of the desk and the halt stay on one line above the three columns.
- Choosing a request brings the smile, the chain and the positions to its options. Without a request, the ticket prices what the trader picks in the chain.
- A price is shown in volatility points first, in dollars or in units of the underlying in one click.
- The volatility is set in the ticket, next to the price it makes: for this request only, or for the whole desk, with the new price and the number of open requests it touches shown before it is applied.
- After a trade, the ticket proposes the hedge of its delta. Nothing is hedged without a click.
- The pricing sheet keeps its look and its gestures of a spreadsheet, and the personal workspaces stay.
- A trader sees every underlying and may filter.

**Consequences.**

- The station is delivered in several changes, behind a setting. The present views stay until the trader who asked for it has validated the station, then they are removed.
- A long queue of requests stays readable, which the strip of layout B did not allow, and the ticket never moves. The sheet has less width than in layout B, so it can also be opened full screen.
- The number of gestures to answer a request, the smoothness, the accessibility and the size of the pages are measured before and after. No budget is relaxed for the redesign.
