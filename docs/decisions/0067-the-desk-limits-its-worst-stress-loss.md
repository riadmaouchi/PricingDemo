# 0067 — The desk refuses a trade that takes its worst stress loss beyond a limit

**Status.** Accepted on 27 December 2026.

**Context.** Decision 0066 shows what the desk would lose after each move of a grid, and limits nothing. The limits on net delta and vega (decision 0027) do not see the options a desk sells far from the money: flat in delta and small in vega, they lose most when the spot moves far.

**Decision.**
- **At a hit, the engine values the options of the trade after each move**, and the desk grain adds that to what it holds. The trade is refused with `StressLossTooLarge` when the worst loss of the grid goes beyond `Quoting:MaximumStressLoss` (5 M$) and is deeper than before. A trade that does not deepen the worst loss is never refused.
- **The desk grain keeps what one unit of each instrument it holds gains or loses in each move** (`UnitShocks`), refreshed with the stress measure every ten seconds and by the trades themselves. The check reads its memory and books without waiting in between, so two hits cannot both use the same room.
- **A refused request is offered the largest part the limit allows**, as for the other limits.
- **An option that cannot be valued in half a second is estimated from its delta and vega**, so a slow engine does not stop the desk from trading.
- The risk strip shows the worst loss against its limit and warns from 80 %.

**Consequences.**
- 5 M$ is a starting value, not a calibrated one: the desk sets its own.
- The limit is on the whole desk with the underlyings moving together: a long position on one can hide a short one on another.
- An estimated chain has no gamma, so its loss is understated until the engine values it.
- Hedges are never refused, whatever they do to the worst loss.
- The backtests replay the limits on delta and vega, not this one yet.
