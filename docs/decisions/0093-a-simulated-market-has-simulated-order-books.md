# 0093 - A simulated market has simulated order books

## Context

On a simulated market a hedge was filled at the composite spot, by a venue named `simulated` (decision 0074): the router, its orders, refusals and savings (decisions 0088, 0089 and 0092) never showed there. The platform of the CI and the client sandbox run on that market, so no end-to-end test could follow a hedge.

## Decision

- On a simulated market the silo builds the order books of the six venues around the composite spot (`SimulatedMarketDepth`, `SimulatedVenueOrderBooks`): one basis point from the spot, eight levels two basis points apart, 10,000 dollars on the first one and twice as much on each next one, with the taker fee of each venue. The router, the orders sent and the trades booked are the code of a live market.
- One venue can be told to refuse every order (`Quoting:HedgeOrderBooks:RefusingVenue`), so that a refusal and the order sent again to another venue are seen on the screens. Only the platform of the CI sets it.
- Real and simulated books are refused together when the silo starts.

## Consequences

- Hedges on a simulated market now pay taker fees, and one beyond about 2.5 million dollars per venue is filled in part.
- A hedge left resting is still filled as before on that market: the simulated venue trades no volume the maker split could read.
- The books are the same at every reading of the same spot: they are not consumed by an order, and no venue answers late.
