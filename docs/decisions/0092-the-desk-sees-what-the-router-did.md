# 0092 — The desk sees what the router did

**Status.** Accepted on 28 December 2026.

**Context.** A hedge is split over several venues, a venue may refuse its order and the rest is sent again (decision 0089). The trader saw the fills and their fees only: not what was sent, refused or sent again, nor whether splitting was worth it. A hedge waiting for the answer of a venue was announced once, then invisible.

**Decision.**

- A booked hedge keeps its routing (`HedgeRoutingLine`): the quantity asked, each order with its limit, time, outcome and reason of refusal, and the venue it is compared with.
- The comparison is made with the single venue that would have cost the least for the whole quantity, fee included, on the books read when the first orders left (`HedgeRoute.CheapestVenueFor`). It is kept with the route before anything is sent, so a restart does not lose it.
- What routing saved is the difference of cost per unit, fees included, over the quantity filled. It is negative when routing cost more, and shown as such.
- When no venue could take the whole quantity alone, nothing is compared.
- The risk strip lists the orders of the latest hedges, and shows each hedge a venue has not answered yet until it is booked.

**Consequences.**

- The gain is an estimate: the single venue is taken at the prices it showed, while the route is taken at what it was filled.
- On the simulated order entry the gain is that of the public books, not of real executions.
- Hedges booked before this release, and hedges filled at the composite spot, have no routing and are not listed.
- A resting hedge sends no order to a venue, so it is not listed either; its fees are.
