# 0095 — The result of the day counts the hedges

**Status.** Accepted on 29 December 2026.

**Context.** The report of the day told what the options of the desk earned since midnight and left the hedges out ([decision 0076](0076-the-result-of-the-desk-is-computed-from-its-trades-and-the-market-history.md)). On a hedged desk the two sides cancel most of the time, so half of the result says little. The positions do not know the hedges, and the desk keeps only its last 50. Sending every hedge to the positions would take one more durable topic, and the Event Hubs namespace is already at its limit of ten.

**Decision.**

- The desk keeps a **ledger of its hedges**: for each underlying and quarter of an hour, the units traded, the dollars paid and the fees, over the last 26 hours (`HedgeLedger`). It is at most about a hundred lines per underlying, kept with the state of the desk.
- The result since an instant is the move of the spot on the units held then, plus what the units traded since are worth less what they cost, less the fees. The spot of the instant is the sample the underlying already keeps every quarter of an hour for 24 hours; midnight always falls on one, whatever the time zone.
- The hedge a client takes with its options ([decision 0045](0045-a-package-hedges-its-delta-on-the-trade.md)) counts, at the spot of its trade.
- A result is told only when every hedged underlying has its prices. The result of the desk is shown only when both its options and its hedges are measured.

**Consequences.**

- No new message, topic or table; any pod answers, since the desk is one grain.
- The period reaches back 24 hours at most: the hedges of an older day cannot be asked again, unlike the options.
- A desk that had already hedged before this release starts its ledger when it is delivered: its hedges are "not measured" until the next midnight.
- The spot of midnight is the first composite spot seen in that quarter of an hour, not the exact price of midnight.
