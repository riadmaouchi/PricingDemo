# 0083 — An option is delivered against its premium, in one transaction

**Status.** Accepted on 28 December 2026.

**Context.** A client who buys an option owes a premium, and the desk owes an option. Settled apart, one side can give without receiving. The token ledger (decision 0082) holds the tokens, but nothing yet said who received which option.

**Decision.**

- The token ledger reads `quoting.trades-executed` in a consumer group of its own and keeps each trade to settle.
- It also holds the options delivered to each account: positive when bought, negative when sold. The payment and the delivery are then two writes of one PostgreSQL transaction, and no protocol between two databases is needed.
- The premium is the price times the quantity times the contract multiplier, rounded to the six decimals of the token. The payment carries the identifier of the trade, so a trade read twice, or by several replicas at once, is paid and delivered once.
- A buyer without enough tokens receives nothing and pays nothing. The trade waits and every replica looks every five seconds for the waiting trades their buyer can now pay, oldest first.
- The desk settles the same way as a client: it pays from its own account the options it buys.
- The password of the ledger on NATS is in a secret of its own. The secret of the other clients is generated once and never written again, so a client added to it later would find no password there, and NATS itself would not start.

**Consequences.**

- The positions of the desk are booked at the trade, as before: a trade that waits for its payment is already a risk of the desk.
- The legs of a package settle one by one. A client whose tokens cover the net premium but not the bought leg receives the sold leg first, then the tokens of that sale pay the other.
- A trade that nobody ever funds waits for ever. Nothing cancels it; the trader sees it in `/v1/settlements?awaitingOnly=true`.
- The first start of the ledger reads the trades the broker still holds, so trades older than the ledger wait for a payment too.
- The result at expiry is decision 0084. The check of the peg is decision 0085.
