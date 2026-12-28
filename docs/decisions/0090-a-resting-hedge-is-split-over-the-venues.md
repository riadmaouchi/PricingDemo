# 0090 — A resting hedge is split over the venues and pays maker fees

**Status.** Accepted on 28 December 2026.

**Context.** A resting hedge order filled as soon as any venue traded through its limit, as if its whole quantity stood on every venue at once, and paid nothing. A real order has to be somewhere, and a venue charges the order that waits (maker) as it charges the one that takes.

**Decision.**

- At every slice, what is left of the order is split over the venues in proportion to the volume each traded in the 15 minutes before the slice (`RestingSplit`). Only past volume decides, never the trades about to be matched.
- Each part fills on the trades of its own venue only, at the limit, when that venue trades through it. The shown size of an iceberg is split the same way.
- The fill pays the maker fee of each venue (`Quoting:HedgeOrderBooks:MakerFees`), shown apart from the price as the taker fees are (decision 0074). A venue whose maker fee is not known gets no part. With the order books off (simulated market), every venue counts and nothing is charged.

**Consequences.**

- Resting orders fill more slowly than before, and closer to what a real one would do.
- The split follows the volume, not the fee: the busiest venue gets the largest part even when it charges more. The trader sees the fees of each venue.
- Splitting again at every slice would lose the place in the queue on a real venue. The model fills only when the market trades through the limit, where the place in the queue does not matter.
- OKX gets no part yet: the feeders do not publish its traded volume.
- The default fees are those of the lowest tier. Kraken, Binance and Bybit publish theirs; those of Coinbase, Bitstamp and OKX were read from secondary sources only, and a desk sets its own.
- Backtests of hedges do not replay resting orders, so they are unchanged.
