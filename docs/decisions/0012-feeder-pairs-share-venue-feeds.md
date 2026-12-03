# 0012 — Feeder pairs share the venue feeds, the first to finish its round takes

**Context.** Every feeder subscribes to every venue feed and pricing drops the duplicates (A/B feeds). That is safe but each replica carries the whole load. The target is equity options: about 1.2 million listed options on 5,000 to 6,000 underlyings of very uneven size (SPY, QQQ, NVDA list tens of thousands of contracts), whose activity moves during the day (open, close, earnings), with 4 pairs of feeders. Replicas stay stateless and all active; no load figure is published or read.

**Decision.**
- Feeders run as a StatefulSet without volume; replica `n` belongs to pair `n / 2`. Both members of a pair subscribe to exactly the same feeds, so a feed is always received twice (A/B) and pricing keeps the newest tick by venue timestamp as today.
- A venue feed is `(venue, underlying)`; an underlying listing more contracts than a threshold is split by expiry `(venue, underlying, expiry)`.
- A pair owns a feed through a claim in Valkey (`SET NX PX`, about 10 s), renewed by both members.
- Relay rounds start at the same clock instants on every feeder. At the end of its round a feeder claims free feeds while its round still has time left: a lightly loaded feeder finishes first and takes most, a saturated one, whose rounds overrun, takes nothing. Valkey orders the claims; nobody measures load.
- A pair whose rounds overrun several times in a row offers the feed with the most listed contracts (a static property of the instruments). It keeps relaying it until another pair has taken it (make-before-break). A pause after each hand-over and a settling time for a feed just moved prevent ping-pong.
- Without Valkey at start, a feeder relays every feed; when Valkey becomes unreachable later, it keeps what it holds. Never a gap, at worst duplicates.

**Consequences.** Load spreads across pairs instead of being carried by every replica, and more pairs add capacity with no other change. Claims are per-feed ownership, not leader election: every replica works. A feed is lost only when both members of its pair are gone, for at most the claim lease and a reconnection. The behaviour is proven by a simulated trading day of 1.2 million options (virtual time, the real sharing code, failures and earnings spikes), Coyote races, and the same scenarios against a real Valkey.
