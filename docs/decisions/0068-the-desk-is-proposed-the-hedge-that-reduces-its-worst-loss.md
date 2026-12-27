# 0068 — The desk is proposed the hedge that reduces its worst stress loss the most

**Status.** Accepted on 27 December 2026.

**Context.** The risk strip proposes the trade on the underlying that cancels the delta. It protects against a small move and says nothing about a large one: a desk short of options loses on both sides, which no quantity of underlying repairs.

**Decision.**
- **The desk hedges its worst loss over the stress grid of decision 0066**, one underlying at a time, with the underlying and at most one listed option.
- **The quantity of underlying is exact**: the worst loss is the highest of straight lines in that quantity, so its lowest point is where two of them cross; the smallest trade reaching it is chosen.
- **The options are those of the expiries the desk already holds**, two-way quoted, the forty closest to the spot per expiry, each valued by the engine after every move. One is bought up to the size shown on the ask, or sold up to the size shown on the bid and never beyond what the desk holds: a hedge does not open a short option. Quantities are whole contracts.
- **What is minimised is the worst loss plus the cost**, half the bid-ask spread of the option, so an option dearer than the loss it removes is not proposed.
- The positions view shows, on demand, no hedge, the delta hedge, the underlying alone and the five best options side by side. **Nothing is sent**: the simulated hedge venue trades the underlying only.

**Measured.** On the reference market of the backtests, ten strangles sold before the shock: worst loss 125,086 $ without a hedge, 118,425 $ with the delta hedge, 53,988 $ with an option. Over the shock itself the desk loses 10,949 $, 11,776 $ and 5,174 $. The recorded results fail the CI if these figures change.

**Consequences.**
- One option at a time: two together could do better, and are not searched.
- The size on the screen limits the hedge; a large book needs several.
- The fees of the venue are not in the cost.
- That comparison is one shock on a made-up market, which shows the calculation does what it says, not what it would earn; a recorded real day is still to be replayed.
