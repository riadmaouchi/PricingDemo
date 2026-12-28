# 0082 — A ledger of a simulated dollar token

**Status.** Accepted on 28 December 2026.

**Context.** Large banks settle between their clients in tokens that stand for a deposit. The desk is to settle premiums and expiries the same way (axis 12 of the improvement plan), without real money and without a blockchain at first. What is needed first is the place that says who holds what, and that never holds more tokens than dollars.

**Decision.**

- A context of its own, `TokenLedger`, with its own service and database: it holds balances, and nothing else may write them.
- The token is simulated, in dollars, with six decimals, as USDC. It has no market name, so nobody takes it for a real one.
- Four movements: a **deposit** brings dollars that wait for their tokens, an **issuance** turns them into tokens, a **transfer** moves tokens between accounts, a **redemption** destroys tokens and pays as many dollars. An issuance never exceeds what the account deposited, and nobody sends more than they hold.
- The sender names each movement (`PUT /v1/transfers/{movementId}`). Sent again, it is recorded once and answered the same; the same identifier with other terms is refused.
- One movement is one PostgreSQL transaction. It locks its accounts in alphabetical order, then the reserve, so two crossed transfers wait for each other instead of blocking each other, and every replica of the service may write. The database refuses a negative balance and a token without its dollar, whatever the code does.
- **The reserve is audited at every issuance**, in that transaction: the tokens of the accounts against the tokens in circulation, the dollars against tokens and dollars waiting, and both against the sum of the movements. Any gap refuses the issuance. Transfers and redemptions go on: a client is never kept from their money by an error of the ledger.

**Consequences.**

- Every movement that changes the reserve waits for the one before it. Transfers do not take the reserve, so they only wait for their own accounts.
- The audit reads every movement at each issuance. It is measured before the ledger grows large; a daily closing would then shorten it.
- A deposit is declared by whoever has the right to move tokens. No bank account confirms it.
- The service is not deployed yet: its rights, its database on each environment and its access from the cockpit come with the next change. Block lists, frozen accounts and the approval of an issuance by two persons are step 12.6.
