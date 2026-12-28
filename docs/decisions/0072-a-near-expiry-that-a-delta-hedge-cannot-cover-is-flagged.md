# 0072 — A near expiry that a delta hedge cannot cover is flagged

**Status.** Accepted on 28 December 2026.

**Context.** In its last days, the delta of an option near the money changes from nothing to everything over a small move of the spot. A desk short of such options can be flat in delta and small in vega, inside every limit, and still lose fast: the hedge is wrong as soon as the spot has moved. No figure of the cockpit said so before the loss.

**Decision.**
- **The risk strip watches the expiries of the next two days** (`Quoting:NearExpiryHorizon`) and shows the one that would lose the most.
- **The figure is a loss in dollars, not a gamma**: the average of what the expiry gains or loses when the spot moves 5 % up and 5 % down. The part a delta hedge covers cancels between the two moves; what is left is what it cannot cover.
- It reads what the desk grain already keeps for its stress limit (decision 0067), refreshed every ten seconds: no further call to the engine.
- **It warns and refuses nothing.** It is measured against 100,000 dollars (`Quoting:NearExpiryLossToWarnAt`), with the meter and the warnings of the limits: amber from 80 %, red beyond.

**Consequences.**
- The threshold is a starting value for the desk to set.
- 5 % is the smallest move of the stress grid: a loss that only appears on a smaller move, pinned to one strike in the last hours, is averaged out.
- An option the engine has not valued yet is left out until it is.
