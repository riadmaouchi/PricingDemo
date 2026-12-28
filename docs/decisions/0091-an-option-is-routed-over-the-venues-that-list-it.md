# 0091 — An option is routed over the venues that list it

**Status.** Accepted on 28 December 2026.

**Context.** The desk shows the best bid and ask of an option across venues, but not what a quantity would cost once the best size is taken. Venues differ by the size they show, the step of their quantities, the currency of their premium and their fee.

**Decision.**

- The pricing engine computes the route of a quantity of one listed option (`OptionRoute`, `IOptionChainGrain.DescribeRouteAsync`), from the quotes it already holds for each venue.
- Venues are taken from the best price once the taker fee is paid, each for whole steps of its own quantity, up to the size it shows. What no venue can take is told, never priced.
- The step of a venue is its minimum quantity in units of the underlying. OKX counts in contracts, so its minimum is multiplied by the size of its contract.
- Each part names the currencies its premium may be paid in. A venue listing the option in two currencies keeps the larger step, since its quotes do not say which listing they come from.
- The route is compared with the cheapest single venue that could take the whole quantity (`BestSingleVenueFor`).
- Nothing is answered without a fresh spot or once the option has expired, and a venue silent for two minutes is left out.

**Consequences.**

- It is a reading: no option order is sent, not even a simulated one. The trader reads it under the option inspector, refreshed every two seconds while open.
- Only the best price and size of each venue are known, not the depth behind them, so a large quantity is told as without a venue although deeper prices exist.
- A premium quoted in tether counts as a dollar, as everywhere the engine reads option quotes.
- Fees are the taker fees already used for crossed markets (`VenueTakerFee`), not those of a given account.
