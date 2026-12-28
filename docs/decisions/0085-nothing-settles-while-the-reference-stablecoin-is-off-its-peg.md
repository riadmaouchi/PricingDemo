# 0085 — Nothing settles while the reference stablecoin is off its peg

**Status.** Accepted on 28 December 2026.

**Context.** The desk token is simulated and always worth a dollar in its ledger. A real one would be a stablecoin such as USDC, and a payment made in a token that is no longer worth a dollar does not pay what is owed. The pricing engine already watches the pegs (decision 0081).

**Decision.**

- USDC is the reference of the ledger. While its peg is lost (more than 0.5 % away from the dollar), no trade is settled and no result at expiry is paid. Trades are still registered, and all of them settle once the peg is back.
- A strained peg does not stop anything: the trader sees it in the cockpit.
- An unknown peg does not stop anything either. USDC not quoted, or a pricing engine that does not answer within five seconds, is an outage and not a loss of value.
- Deposits, issuances, transfers and redemptions asked by a trader stay open. A holder must be able to leave at any time.
- The ledger reads the peg as a client of the Orleans cluster, like the gateway and the assistant. `GET /v1/settlement-opening` tells whether settlement is open, and why.

**Consequences.**

- Where the ledger is configured to join the Orleans cluster, it starts only once the pricing engine runs, like the gateway. Without the `Orleans` settings it settles with an unknown peg.
- If the pricing engine stops while the peg is lost, the peg becomes unknown and settlement opens again.
