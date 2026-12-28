# 0042 — Desk hedges go to a simulated venue

**Context.** The risk strip proposed a delta hedge per underlying (sell or buy the units that cancel the desk dollar delta at the composite spot), but the trader could neither send nor record it, so the desk exposure never reflected a hedge. The platform has no execution venue: it reads public market data only. The maintainer chose a simulated venue (20 December 2026).

**Decision.**
- A hedge is sent from the risk strip in one click (`Hedge` on the quote request hub, trader role). The desk grain (`QuoteBlotterGrain.HedgeAsync`) executes it through a port, `IHedgeVenue`; the only adapter today, `SimulatedHedgeVenue`, fills the whole quantity at the composite spot of the underlying (`IUnderlyingGrain.DescribeCompositeSpotAsync`) and refuses when there is none (`NoVenuePrice`).
- The fill is booked into the desk exposure as a holding without expiry (`DeskHedge.Greeks`, dollar delta at the fill price, no vega), so limits and the risk strip see it; it is kept with its author, price and venue (the last 50, `DescribeDesk().Hedges`) and logged.
- Hedging is allowed while quoting is halted: it only reduces risk.

**Consequences.**
- Since decision 0074 the simulated venue fills on public order books, with fees, when the market is live.
- A real venue later is one more adapter of `IHedgeVenue` with its credentials, nothing else changes.
- The dollar delta of a hedge stays at its fill price: a spot move changes the delta of the options but not of the hedge, which is a simplification of a simulated venue.
- Hedges are desk exposure only; client positions and the Positions service are unaffected.
