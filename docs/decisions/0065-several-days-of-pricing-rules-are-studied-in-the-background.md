# 0065 — Several days of pricing rules are studied in the background, a day at a time

**Status.** Proposed on 25 December 2026.

**Context.** A comparison of pricing rules answers within one request, so it values at most two hours of market (decision 0064). A trader choosing a half spread wants several days, which takes minutes to hours. Every replica of the backtester is active and may stop at any time.

**Decision.**
- **A study is a list of days, and a day is the unit of work.** Every replica looks for unfinished studies every ten seconds, claims a day with an expiring lock (20 minutes), replays it and keeps its result. A replica that stops loses at most its day, taken again once the claim expires. The same day replayed twice gives the same result, so a lost claim costs time and never a wrong figure. There is no queue and no leader.
- **Studies live in `desk-state`**, with the other durable state of the desk: the question, one result per day, the attempts, for thirty days. A report is a few kilobytes per day; the market and the trades are not kept.
- **A day too busy for one replay is cut in two**, again and again down to ten minutes or so, and its parts are added. Memory stays bounded by the two hours of one replay. A part still too busy is told in the report instead of being dropped in silence.
- **An attempt is counted before the replay.** A day that fails five times, or stops the process five times, is reported unanswered and the study goes on.
- **A trader has one unfinished study at a time**, of fourteen finished days at most, and reads only their own.

**Consequences.**
- The desk starts flat each day, and again in each part of a day that was cut: the peaks of exposure are those of the parts, and the inventory lean is weaker than it was live.
- The limits of decision 0064 stay: only traded requests are replayed, with the pricing parameters of today and without the desk marks.
- Without `desk-state` or the request history the studies answer 503, and the other comparisons are unchanged.
- A replica replaying a day still answers the comparisons asked over HTTP, from the same 384 Mi: to be measured on a recorded day before the limit is trusted.
