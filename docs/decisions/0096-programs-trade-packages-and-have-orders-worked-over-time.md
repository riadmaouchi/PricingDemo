# 0096 — Programs trade packages and have orders worked over time

**Status.** Accepted on 29 December 2026.

**Context.** The client API ([decision 0077](0077-a-client-program-trades-through-an-api-of-the-client-gateway.md)) traded one option at a time, while the client site offers packages of several options and parent orders the desk works over a duration.

**Decision.**

- **A package is a quote request like another.** `PUT /v1/quote-requests/{requestId}` takes either `option` or `legs` (2 to 4, each with its option, side and ratio), never both. It is followed, traded and cancelled through the same calls, at one price for the package. The answer carries its legs; for a single option they are empty, and nothing else changes for the programs already written.
- **A parent order is a resource of its own**, `/v1/parent-orders/{orderId}`, under an identifier the program chooses. The same order sent again returns the one already started; its start is the moment the desk first received it, so sending it again never extends it. The same identifier with other terms is refused.
- **The client may stop its order** (`DELETE`). Pausing and resuming stay with the trader. What is done stays done, and the answer tells how much. A program that could start an order for a week and not stop it would be a risk for its owner.
- The scope stays `quote-requests.trade`: both are trades of the same client, under the same limits.

**Consequences.**

- A parent order is read by asking again; it has no stream of events.
- The orders refused by the desk are answered `409` with their reason and are not kept as orders.
- The client site offers the same right: a client stops its own order from its list of orders, after confirming. Pausing and resuming stay with the trader.
