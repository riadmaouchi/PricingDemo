# 0066 — The desk is revalued under market shocks, not only measured by its greeks

**Status.** Accepted on 27 December 2026.

**Context.** The desk measured its risk with its net delta and vega, both taken at the trade, and limited them. Neither says what a crash costs: a desk short of options can be flat in delta and lose heavily when the spot moves 20 %. The risk ladder of the cockpit draws the book of one underlying up to 10 % either way, from the greeks to the second order, in the browser of the trader, without the hedges.

**Decision.**
- **Every option the desk holds is valued again by the pricing engine after each move**, on a grid of nine spot moves (−30 % to +30 %) and four volatility moves (−10 to +25 points). The figure of a move is the change of value of the whole desk, hedges included.
- **The volatility of a strike stays with the strike**: the desk volatility of the option is shifted by the points of the move and is not read again on the smile at the new moneyness. Time does not pass.
- **The underlyings move together.** The figure of the desk is the sum of the underlyings for one move; each underlying is also told alone.
- **The desk keeps the units it holds** next to its greeks (`DeskBook`), option by option, booked and released with them. A chain whose units are not known, held since before this decision, or that the engine cannot value now, is estimated from its delta and vega and named as such.
- **One measure serves everyone** (`DeskStressGrain`), kept for ten seconds.

**Consequences.**
- The worst loss is the worst of this grid, not a bound: a move beyond 30 %, or a smile that changes shape, can cost more.
- An estimated chain has no gamma, so its loss is understated for a desk short of options. The cockpit names these chains.
- There is no probability attached to a move. A value at risk needs recorded history and comes later.
- The worst loss is shown and limits nothing yet; the limit is a decision of its own.
