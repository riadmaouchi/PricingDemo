# 0057 — A recorded day is replayed through the pricing entities, not through the grains

**Status.** Accepted by the maintainer on 23 December 2026.

**Context.** The execution plan (B1) replays a recorded day to backtest quoting rules, and asks for the same quotes, trades and P&L each time. It suggested driving the grains with a replay clock. Grains keep Orleans timers, one-way calls between silos and activations on the real clock: the order in which a spot and a chain quote reach a grain is not fixed, so two replays of one day could differ, and a day could not run faster than its timers.

**Decision.**
- **The replay drives the code the grains drive**: `CompositeSpot`, `StablecoinBasis`, `VenueChainQuotes` and `OptionChainPricingSheet`, all of which take the time as an argument. `OptionChainReplay` advances the recorded time by the revaluation interval and applies the rules of the grains (`RevaluationSchedule`, the one class both use): revalue when the market changed, otherwise at the time decay rate, read the tether basis at its refresh rate. The hedge backtest (B3) already works this way with `HedgeOrder`.
- **The order is fixed by the data**: ticks are sorted by venue time, then venue, then contract, whatever order they were read in.
- **No look-ahead.** An option sample is stamped with the start of its second but may have been quoted at its end: the replay delivers it once the second is over.
- **The cadence comes from the caller**, so a replay uses the options of the live silo.

**Consequences.**
- What only the grains do is not covered by a replay: placement, reactivation, message loss. `Pricing.Grains.Tests` covers those.
- The order of the steps (basis, spot, option quotes, revaluation) is written in the replay; the grains spread it over their timers.
- Option quotes are replayed at one second, a second later at most than they were live: a backtest reads mark-outs and hit ratios at that precision.
- The history keeps neither the sizes shown nor the futures price quoted with the options. A replay therefore has no size adjustment, and an expiry without put-call parity is valued at the calibrated carry instead of the futures carry. Recording both comes before the quoting backtests (B2) rely on them.
