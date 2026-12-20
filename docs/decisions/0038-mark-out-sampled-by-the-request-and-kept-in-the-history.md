# 0038 — Mark-out sampled by the request, kept in the request history

**Context.** A dealer judges its client flow by mark-out: how the market moved against the desk 1 s, 10 s and 1 min after each trade, per client. The platform kept nothing after a trade: the request grain stops following its chain once settled, and the request history archives the request as it stood at settlement. Placing it was agreed with the maintainer (20 December 2026): the request history keeps it.

**Decision.**
- The request samples its own mark-out. Once traded, `QuoteStreamGrain` keeps following the chains of its legs and records, at 1 s, 10 s and 60 s after the trade, the screen mid of each leg (the theoretical value when the screen is one-sided), with the time it was read. The refresh timer, which already keeps a traded request alive, takes the samples; the samples are journaled with the request.
- The request is archived once its last sample is taken, or 2 minutes after the trade with the samples it has: `QuoteRequestSettled` carries the mark-out points (horizon, package mid, desk mark-out per contract, read at). A request that was not traded is archived at once, as today.
- The desk mark-out of a horizon is, per contract of the package, `(trade price − mid)` when the client bought and `(mid − trade price)` when it sold: positive when the market moved in the desk's favour.
- The request history stores the points with the archived request and answers them per request and summed per client and horizon (`request-history.read`, trader only), which the cockpit shows.

**Consequences.**
- Every replica stays active: the sampling lives in the request grain (one activation per request in the cluster) and the history consumes a durable, competing, idempotent topic, as before. A silo lost during the minute after a trade loses the samples not yet journaled; the reactivated request archives with the points it has, marked incomplete, never invented.
- Archiving waits up to 2 minutes after a trade instead of happening at once; the request history shows a traded request a minute later than before.
- Mark-out uses the screen mid the platform sees (best bid and ask across venues), not a venue the client could have traded on; the same reference as the desk edge of the pricing trace (`LegPricingTrace`).
