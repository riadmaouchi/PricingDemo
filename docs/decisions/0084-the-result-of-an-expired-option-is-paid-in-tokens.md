# 0084 — The result of an expired option is paid in tokens

**Status.** Accepted on 28 December 2026.

**Context.** The token ledger delivers an option against its premium (decision 0083). At expiry the option is worth its intrinsic value, and that value was only a line in the positions of the desk: the client received nothing.

**Decision.**

- Every minute, each replica looks for the options its clients still hold after their expiry. Fifteen minutes after the expiry, it settles them at the delivery price.
- An option bought by a client is paid by the desk, an option sold by a client is paid to the desk. The payment and the end of the option in both accounts are one PostgreSQL transaction, under the lock of the two accounts, so several replicas pay a result once.
- An option that ends worthless leaves both accounts without a payment.
- The delivery price comes from the positions service, which already reads it for its own settlement, over gRPC (`DeliveryPriceService`). The ledger calls it as itself, with an identity that may only read positions. No topic is added: the event hubs of the platform are at their limit.
- The ledger keeps the first price it reads for an expiry and uses it for good. The venue lists only its last thirty deliveries, and a client may pay later than that.

**Consequences.**

- A client who owes a result without having the tokens keeps the expired option, visible in `/v1/accounts/{accountId}/options`, until the tokens are there. Nothing forces the payment yet: the margin (next step of the plan) is what covers it.
- The same is true of the desk: it must hold tokens before it can pay its clients.
- A trade paid after the expiry of its option is delivered, then its result is paid at the next round.
- Without `InternalServices:PositionsGrpc`, or where the positions service does not run, no result is paid.
- With Entra ID, the token ledger needs an application of its own with the role `positions.read`.
