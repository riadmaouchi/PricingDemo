# 0052 — A hedge worked over time is a parent order grain beside the desk

**Context.** A desk hedge goes to the venue in one order (decision 0042): the risk strip proposes the delta of an underlying and the trader sends it at once. On a real venue fifty bitcoins in one order move the market; desks work such a hedge over time, as TWAP, VWAP or a share of the traded volume. The execution plan of 22 December 2026 (item A1) asked for it, the maintainer agreed to start with the backend.

**Decision.**
- A hedge worked over time is a parent order: one `HedgeOrderGrain` per order (keyed by a Guid), in the quoting part of the pricing silo, its state in the `quoting` grain storage (`desk-state`). One activation in the cluster, so every replica of the silo stays active and none leads.
- The rules are pure entities: `SlicingSchedule` says how much should be done by an instant and the next slice (TWAP in equal parts of the duration, VWAP along a volume profile, POV a share of the venue volume), never beyond the limit price; `HedgeOrder` keeps the lifecycle (working, paused, done, cancelled, expired), the fills, the arrival price and the market samples of the benchmarks. Past the deadline the order sends what remains once within the limit, for one minute (`ClosingWindow`), then expires with what it filled.
- A grain timer slices while the order is active (`Quoting:HedgeSliceInterval`, 10 s); an Orleans reminder (`hedge-order-slices`, every minute) reactivates the order after a silo failover and is removed once the order is over.
- Each slice goes through the desk grain (`HedgeSliceAsync`), the one place that executes on `IHedgeVenue`, books the exposure and keeps the hedges. A slice carries its own id, persisted by the order before the call, and the desk returns the hedge already executed under that id: a slice retried after a crash is never executed twice.
- POV is refused (`VolumeNotAvailable`) until the feeders publish the traded volume of each venue; VWAP without a volume profile works as TWAP.

**Consequences.**
- The desk grain lists the latest 50 hedge orders it was told of, newest first (`FollowHedgeOrderAsync`, called by an order once it starts); an order states what a trader may do with it now (`HedgeOrder.AllowedActions`: pause and cancel while working, resume and cancel while paused, nothing once over), as requests do (H1).
- The gateway starts, pauses, resumes, cancels and lists hedge orders for traders (`QuoteRequestHub.StartHedgeOrder`, a duration of 1 minute to a day from now); the risk strip works the proposed hedge over time (TWAP, VWAP or POV with its share of the traded volume, a duration, an optional limit) next to the hedge in one click, and lists the latest orders, working and paused first, with the share filled, the average price, the slippage against the TWAP of the period and the actions the order allows (`HedgeOrders`, `HedgeOrderLauncher`). The agent reads them with the read-only MCP tool `describe_hedge_orders`.
- A real venue keeps the same shape: `IHedgeVenue` executes a slice, the parent order does not change.
- Backtests of the hedge algorithms (execution plan, B3) replay recorded markets through the same entities.
