# 0075 — The profit of a client counts the market and the hedge

**Status.** Accepted on 28 December 2026.

**Context.** The desk knew the margin of each trade and how the market moved after it (decision 0038), each on its own. A client can pay a good margin and still cost money, because the market moves against the desk right after their trades or because their trades are expensive to hedge. Nothing said which spread a group of clients should be quoted.

**Decision.**

- For each client, over at most 31 days, the request history sums three amounts of their trades (`ClientProfit`, `/v1/requests/client-profits`): the margin against the screen mid at the trade, the market move over the next 60 seconds, and the dollar delta the trade left to the desk. The first two add up to the 60-second mark-out.
- The delta of each leg is kept in the pricing trace of the trade and its net value is archived with the request (`desk_dollar_delta_per_package`). It is zero when the client took the delta hedge leg.
- The cockpit takes the cost of hedging off that result. **The cost is an assumption the trader types**, in basis points of the delta traded, 5 by default. It is not derived from the hedges really sent, which cover many trades at once.
- The result is shown per client and per client tier, the largest loss first, with the **break-even spread**: how many times the current margin gives a result of zero. It is shown from 20 measured trades on, and only when the margin is positive.
- The figure is a proposal. No pricing rule changes by itself: the trader edits the rule of the tier.

**Consequences.**

- A trade without a two-sided screen, a 60-second mark-out or a known delta is counted but not measured; every trade made before this release is in that case, since its delta was not kept.
- Each trade is charged its own hedge, without netting between clients: the cost is an upper bound.
- The trades of one client over several tiers count in the tier the client has today.
