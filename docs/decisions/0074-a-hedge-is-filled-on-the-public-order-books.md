# 0074 — A hedge is filled on the public order books, its fees shown apart

**Status.** Accepted on 28 December 2026.

**Context.** The simulated venue (decision 0042) filled any quantity at the composite spot, for free. A hedge of 100 bitcoins cost nothing on the screen, although it crosses a spread, walks through an order book and pays a fee to each exchange. On 28 December 2026, buying 100 bitcoins cost 6.4 basis points on Kraken alone, 25.6 on Coinbase, 45.6 on Bitstamp and 4.6 split over the three, before fees.

**Decision.**

- When a hedge is executed, the public order books of Kraken, Coinbase and Bitstamp are read over REST (`IVenueOrderBooks`, `PublicVenueOrderBooks`), each on its own: a venue that fails or does not answer within `Quoting:HedgeOrderBooks:ReadTimeout` (2 s) is left out. A book whose best bid or ask is more than 2 % from the composite spot is ignored.
- The quantity takes the cheapest levels of all the books, taker fee included (`HedgeRoute`).
- **The fees are never mixed with the price.** The price of a hedge is what the books paid, the exposure and the slippage are measured on it, and the fees are kept next to it, in total and per venue (`DeskHedgeLine.Fees`, `HedgeVenueShare`). The trader sees them in the notice of a hedge, on each hedge order, and in the risk strip, hedge by hedge and venue by venue, in dollars and in basis points.
- A hedge order never takes a level beyond its limit price. A hedge the books cannot fill whole has no price (`NoVenuePrice`); the slice of an order is then given back and computed again at the next interval, so a paused or expired order never sends an old slice.
- Without any usable book, the hedge is filled at the composite spot as before, without fee.
- The books are off by default and in every simulated market, where real prices must not be mixed with simulated ones. The chart turns them on for a live market (`quoting.hedgesOnOrderBooks`), Aspire too.

**Consequences.**

- It is still a simulated fill: no order leaves the platform, and the books are not consumed by our own hedges.
- The default fees are those of the lowest volume tier: 0.80 % on Kraken, 0.60 % on Coinbase, 0.40 % on Bitstamp (the last one read from secondary sources only). At that tier the fees weigh far more than the spread, so the split goes first to the cheapest venue in fees; a desk sets its own in `Quoting:HedgeOrderBooks:TakerFees`.
- Read live by the adapter on 28 December 2026, in 1.1 s: buying 1 bitcoin goes to Bitstamp alone, 0.6 basis points from the mid and 40 of fees; buying 100 goes to Bitstamp (66.2), Coinbase (24.8) and Kraken (9.0), 11.3 basis points from the mid and 48.5 of fees, 23,465 dollars.
- A resting slice fills at its limit without fee: maker fees are not modelled.
- The fees are shown, not deducted from the profit and loss of the positions, which holds client trades only.
