# 0102 — The desk stays one grain

**Status.** Accepted on 29 December 2026.

**Context.** `QuoteBlotterGrain` is the one place that knows the desk: it follows every request, admits new ones, halts, holds the exposure and decides on the risk of each trade. Orleans runs it on one thread, on one silo. Splitting the risk from the following of the requests was considered, for fear that this one grain limits the desk.

**Measured** (`DeskFollowingBenchmarks`, `DeskRiskBenchmarks`, [benchmarks](../benchmarks.md)):

- Recording a new price of a request and telling one trader takes 5 µs with 200 requests followed, 47 µs with 2,000.
- Deciding whether a trade is within the stress limit takes 0.04 ms with 100 options held, 0.37 ms with 1,000.
- The state is written before a trade is confirmed, and Orleans groups the writes asked for while one is under way: with a store answering in 5 ms, 1,000 trades arriving together cost two writes and the last one waits 13 ms.

**Decision.** The desk stays one grain. Its code is divided by responsibility into classes, inside the grain.

- A trade checks the halt, the limits and the exposure in one turn. Two grains would need a call between the check and the booking, and a rule for what happens when it fails.
- Nothing measured comes near the limit: 2,000 requests whose price changes four times a second take about 40 % of one core for each trader watching, and a decision of 0.37 ms leaves room for some 2,700 trades a second.

**Consequences.**

- The cost of a price grows with the number of requests followed, and again with each trader watching. A desk of several thousand open requests is where to look first: read only what changed, instead of comparing every request.
- A crash of the silo that holds the desk still stops admissions and hits for as long as Orleans takes to start it elsewhere, whatever the division of the code.
- The figures come from a benchmark on a workstation. The load scenario on the running platform remains to be done.
