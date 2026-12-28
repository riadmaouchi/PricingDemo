# 0086 — A client who sells options pledges tokens

**Status.** Accepted on 28 December 2026.

**Context.** A client who sold an option may owe much more at expiry than the premium received (decision 0084), and nothing held that money. Tokens move at any hour, so the collateral can be asked on a Sunday night as on a Tuesday morning.

**Decision.**

- **Pledge.** An account sets tokens aside. They stay in the account and in circulation, but cannot be sent nor redeemed. A pledge and its release are movements like the others: named by the sender, recorded once, audited with the reserve.
- **What is required.** The worst debt of the client over 21 market moves: the spot by up to 15 % and the volatility by up to 10 points, both ways. The pricing engine values each option after each move, at the volatility of the desk. Options on one underlying cover each other move by move; options on different underlyings never do. A client who only bought options owes nothing.
- **Haircut.** A pledged token counts for 99 % of a dollar while USDC holds its peg, 95 % while the peg is strained or unknown, 85 % once it is lost.
- **Margin call.** Every minute, each replica measures the clients who sold options. A client short of collateral has one open call, whatever the number of replicas, with an hour to answer. It closes by itself once the pledge covers the margin.
- **Release.** Refused below what the margin needs, and refused while the margin cannot be measured. The check is made again under the lock of the account.
- **Unknown market.** An option sold whose chain is stale, silent or not listed leaves the margin unmeasured: no call is opened nor closed, and the answer says so.
- **At expiry**, the pledge pays what the balance cannot, when it is enough to pay the whole result.

**Consequences.**

- The haircuts, the moves and the hour are starting values, not calibrated on past crises. A move beyond 15 % is not covered.
- An overdue call is shown, and nothing else happens: no option is closed, and the client may still trade.
- The premium is paid to the client before any pledge is asked: the margin is not checked before the trade.
- A trade that waits for its payment is not in the margin yet, since its option is not delivered.
- Clients follow their margin on their portfolio page but do not pledge by themselves: traders do it for them.
