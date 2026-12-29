# 0094 — The dollar tick of an option keeps still while the spot barely moves

**Status.** Proposed on 29 December 2026.

**Context.** Deribit quotes its bitcoin and ether options in the underlying: a tick is 0.0001 or 0.0005 bitcoin. The desk quotes in dollars, and converted that tick at every spot. The grid the prices are rounded to therefore moved with each spot update, and with it every bid and ask, without the option being worth a different number of ticks. The review of December (C8) asked to measure it before choosing a fixed grid.

Measured on the code that quotes, on a synthetic spot moving every 250 ms at 55 % of annual volatility, 300 requests of two minutes for calls of 2, 30 and 180 days:

| | Tick converted at each spot | Tick converted at a steady spot |
|---|---|---|
| New versions of a price per minute | 239 | 5 to 12 |
| Versions that keep the same number of ticks | 96 to 98 % | 0 to 13 % |
| A client buying on the price seen 750 ms ago finds a higher one | 50 % | 2 to 4 % |

More than nine in ten of those higher prices were higher by less than half a tick, yet each is a price "worse than the one seen" for the last look.

**Decision.** The tick is converted at the spot rounded to half a unit of its second digit (`PremiumTickSchedule.ConversionSpotOf`): 60,000 between 59,750 and 60,250, 3,300 between 3,275 and 3,325. The step of the schedule (0.0001 or 0.0005) is still chosen on the real spot.

**Consequences.**

- A price changes when the option is worth another tick, and stays executable as seen in between.
- The tick of the desk is at most 2.5 % away from the tick of the venue: 6 dollars instead of 5.98. The theoretical value is untouched, only its rounding changes.
- When the spot crosses one of these thresholds every price of the chain is rounded again, once.
- Options quoted in dollars are not concerned.
- The figures come from a synthetic spot. A recorded day would give the real frequency of the moves, not the comparison between the two grids.
