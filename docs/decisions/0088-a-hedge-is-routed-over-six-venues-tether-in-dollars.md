# 0088 — A hedge is routed over six venues, tether counted in dollars

**Status.** Accepted on 28 December 2026.

**Context.** A hedge was split over the order books of Kraken, Coinbase and Bitstamp (decision 0074), the venues quoting in dollars. The deepest books of bitcoin are elsewhere: OKX, Binance and Bybit, which quote it in tether. A price in tether is not a price in dollars: on 28 December 2026 a tether was worth 0.9990 dollar, 10 basis points, more than the spread of any of the six books.

**Decision.**

- The books of OKX (400 levels), Binance (1,000) and Bybit (1,000) are read next to the three others, under the same rules: each on its own, left out when it fails, is late or is more than 2 % from the composite spot.
- A book says the currency it is quoted in (`VenueOrderBook.QuoteCurrency`). Every price of a book in tether is multiplied by the price of a tether in dollars before the levels compete, so the price, the fees, the exposure and the limit of an order stay in dollars.
- That price is the peg the desk already watches (decision 0081). A venue is set aside when the peg is lost (beyond 0.5 %) or unknown: a hedge never assumes that a tether is a dollar.
- The default taker fee of the three venues is 0.10 %, the one of their lowest tier, to be replaced by the desk's own in `Quoting:HedgeOrderBooks:TakerFees`. Binance and Bybit publish it on their own pages; for OKX it was read from secondary sources only.

**Consequences.**

- Computed on the six live books on 28 December 2026, by a script applying the same rule: buying 100 bitcoins cost 9.0 basis points from the mid and 10.0 of fees over Binance, OKX and Bybit, against 10.8 and 48.8 over the first three. With the same fee everywhere the quantity spreads over all six, 3.6 basis points from the mid.
- With the default fees the three new venues take nearly everything, because of their fees and not of their prices. A desk that has not set its own fees reads a route that is not its own.
- The hedge is still simulated. A real one on these venues would leave the desk short of tether: the cost of buying it, and the risk of holding it, are not counted.
- Whether a desk may trade on each venue from its country is not checked: a venue that refuses the request is left out like one that is down.
- Without a feed of tether prices the desk is back to three venues.
