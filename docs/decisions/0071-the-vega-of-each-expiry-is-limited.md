# 0071 — The vega of each expiry is limited

**Status.** Accepted on 28 December 2026.

**Context.** The desk limits its net vega across everything it holds (decision 0027). Long vega in January and short vega in March cancel in that figure, although the two volatilities do not move together: the volatility of a near expiry moves far more than that of a distant one. A calendar position of any size passed the limit.

**Decision.**
- **Each expiry of each underlying has its own limit**, 150,000 dollars per volatility point by default (`Quoting:MaximumNetVegaPerExpiry`), next to the 250,000 of the whole desk.
- It follows the rules of the other greek limits: checked at the hit in the desk grain, refused with `ExpiryVegaTooLarge`, the largest part still allowed offered to the client, and **a trade that reduces the vega of an expiry is never refused**.
- **The risk strip shows the expiry that carries the most vega**, long or short, against that limit, and warns from 80 %.
- Backtests of the quoting rules apply it too, with the value of the configuration.

**Consequences.**
- The default leaves room for the largest trade the desk accepts (100,000 per point) and half of another: it is a starting value for the desk to set.
- The vega is the one taken at each trade (decision 0027), not revalued as the market moves.
- The delta keeps one limit per underlying: the deltas of two expiries of the same underlying do hedge each other.
