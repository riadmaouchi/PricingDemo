# 0060 — An option expires at the time of its product

**Status.** Accepted by the maintainer on 24 December 2026 for the order of the work: index options on a simulated market first, a real source once a market data licence exists.

**Context.** The platform assumed that every option expires at 08:00 UTC, as the crypto venues do. The assumption is written in pricing, quoting, positions, the market data simulator and the desk. An S&P 500 option settled at the close expires at 16:00 in New York, which is 21:00 UTC in winter and 20:00 UTC in summer. Priced to 08:00, it would lose half a day of time value, which is most of the value of an option on its last day.

**Decision.**
- **The expiry time belongs to the product**, not to the chain nor to the venue: `OptionProduct` holds a local time and a time zone, and gives the instant of any expiry date, listed or not. The forward curve and the unlisted options need dates that no venue lists.
- **Instruments publishes it** in its contracts (`OptionProducts`). It is a fact about a market that changes about as often as code does, so it is code read in process and not a call: no pricing path waits for it, and it cannot be missing.
- **A product may have a trading calendar** (`ITradingCalendar`): opening and closing times, holidays, and short days. `NewYorkStockExchangeCalendar` writes the rules of the exchange, checked against QuantLib up to 2059. An option expiring on a short day expires at the early close, 13:00 in New York.
- **The simulated market trades the S&P 500** (`SPX`) next to BTC and ETH, only while New York is open, on expiries moved to the trading day before when a Friday is a holiday.
- **An underlying nobody named is a crypto option**, 08:00 UTC, as before.
- **Time zones come with NodaTime**, as in decision 0058: our images hold no time zone data.
- **The desk and the client site read a table generated from the same code** (`optionProducts.generated.ts`, checked by `OptionProductsOfTheDeskTests`), as the messages of the gateway are. An expiry stays a date in every message.
- **Each context reads it through a port of its own** (`IOptionExpirySchedule` in pricing, quoting and positions).

**Consequences.**
- Prices of crypto options do not change.
- Adding a product, or changing its hours, is a release of the services that use it. During a rollout two versions may disagree, which only matters for a product being added.
- One product per underlying: S&P 500 options settled at the open (the monthly ones, at 09:30) are not covered. They need a product on the chain, not only on the underlying.
- The desk exposure forgets a chain, the positions settle and the simulator quotes at the expiry time of the product. Deribit knows nothing of an index: a product with an exchange calendar settles at the official close of its index, read from FRED (`SP500`, decision 0035).
- The replay of recorded requests keeps 08:00, since it replays crypto options only.
- Outside the session the simulated index sends no quote, so its spot goes stale and requests for stream are refused, as for any market gone silent. The cockpit and the client site then say when the market opens instead of the age of the last spot; the sessions they read are generated from the same calendar (`tradingSessions.generated.ts`) and loaded only for a product that has one. The desk does not say yet that the market is closed rather than broken.
- The calendar knows the rules, not exceptional closures (a day of national mourning, a storm).
- The desk knows the short days until the end of 2029; the table is generated again after that.
- The size of a contract belongs to the product too (`ContractMultiplier`: 100 for the index, 1 for crypto). A request keeps it in its journal, and its premium, notional, vega, desk exposure and delta hedge are computed on quantity times that size; the number of contracts itself is unchanged.
- The results of positions, and every amount and greek the cockpit and the client site compute from a quantity, count the units too (`unitsOf` on the desk, read from `optionProducts.generated.ts`). The mark-out per client of the request history counts them when it is read, so what is archived stays per package.
- Simplified for now: options stop at 16:00, not at 16:15.
