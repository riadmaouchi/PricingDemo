# 0089 — A hedge follows the order it sends to each venue

**Status.** Accepted on 28 December 2026.

**Context.** A hedge read the order books and was filled at once at the prices read (decisions 0074 and 0088). A real venue is different: the price may be gone when the order arrives, the venue may refuse, fill a part, or not answer at all. The last case is the dangerous one. An order without an answer may have been executed, and sending its quantity elsewhere would hedge twice.

**Decision.**

- Each venue gets one child order for its share (`ChildOrder`), limited to the worst price of that share, executed at once or not at all for what is left. It is sent, then filled, filled in part, rejected with a reason, or unanswered.
- What is left goes to the other venues, on books read again, in three rounds at most (`RoutedHedge`). A venue that refused, filled a part or did not answer gets nothing more from this hedge.
- **The quantity of an order without an answer is held.** It is neither counted as done nor sent elsewhere until its venue tells what became of it. The sum of what is filled and what is held never exceeds the quantity asked; a property test checks it whatever the venues answer. An answer that cannot be true (more than the order, no price) counts as no answer.
- One grain per hedge (`HedgeRouteGrain`) writes the child orders in `desk-state` before they leave. After a crash, or on a second call, it only asks the venues what became of them and sends nothing new.
- A hedge that waits for a venue is not booked and answers `AwaitingVenue`. The desk asks again every `Quoting:AwaitedHedgeRetry` (5 s) and books it once every order has an answer. A hedge order keeps its slice until then, even when it is cancelled meanwhile.
- A hedge is booked for what was filled, which may be less than asked. The grain forgets the hedge once it is booked.

**Consequences.**

- The first round still needs books deep enough for the whole hedge, otherwise it has no price (`NoVenuePrice`). Only what goes wrong afterwards gives a part.
- The simulated venue reads its book again when the order arrives, so the price may have moved, as in reality. It always answers: only the tests have a silent venue.
- The orders of one hedge are not taken out of the simulated books: a second round on a venue that filled everything sees the same quantity again.
- While a venue stays silent, the desk exposure lacks what may have been executed. The trader is told to wait, and nothing shows the held quantity yet (step 13.5).
- There is no alert when a venue stays silent for long.
