# 0045 — A package hedges its delta on the trade, never on a venue

**Context.** A professional taker often wants an option or a package without its delta, as Paradigm offers with "Add future": the dealer adds a leg on the underlying that cancels the delta of the package. The desk already proposes and records its own hedges on a simulated venue (decision 0042). The maintainer chose that the client's hedge leg is recorded on the trade and never sent to a venue (20 December 2026).

**Decision.**
- A client ticks "Hedge the delta with the underlying" on the ticket; the request carries it (`StreamRequest.HedgesDelta`, `QuoteStream.HedgesDelta`, kept in the journal and recorded in the request decision).
- At the hit, the trade carries one leg on the underlying (`Trade.DeltaHedge`, `PackageDeltaHedge`): the units that cancel the client's dollar delta of the quantity traded, at the spot of the trade, sold when the options leave the client long delta and bought otherwise (`PackageDeltaHedge.Cancelling`). Without a delta or a spot there is no leg.
- The desk takes the other side of that leg: it is part of the greeks the desk reserves at the hit (`QuoteStream.DeskGreeksOf`), as a holding without expiry like a desk hedge, so a hedged trade leaves the desk delta unchanged and its vega whole, and limits read it so.
- The client sees the leg pending on the ticket, then on the trade; the trader sees the same in the request detail. The option price is unchanged: the hedge leg trades at the spot, without spread.

**Consequences.**
- No venue order: the leg exists on the trade and in the desk exposure only. A real execution later is an adapter beside `IHedgeVenue`.
- Positions books the options of the trade, not the hedge leg; the client's portfolio does not show it yet.
- The units are rounded to 8 decimals, so a hedged trade leaves the desk at most a few cents of delta.
