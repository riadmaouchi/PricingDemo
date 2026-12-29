# 0034 — Quoting runs in the pricing silo until a measurement says otherwise

**Status.** Accepted. The way out it describes exists since [decision 0099](0099-quoting-may-have-its-own-silos.md), off by default.

**Context.** Quoting is its own bounded context (`Quoting.Entities`, `Quoting.Grains`, `Quoting.Contracts`), but its grains were registered in `Pricing.Silo` (`AddQuotingGrainServices`) without the choice ever being written down. A `QuoteStreamGrain` follows the `OptionChainGrain` of its chain on every refresh, and the question "is there a pod for requests for quote?" came up on 17 December 2026.

**Decision.**
- `QuoteStreamGrain` and `QuoteBlotterGrain` stay in the pricing silo. Orleans places one grain per request on any silo pod, so requests already spread over every active replica, and a lost pod reactivates its requests elsewhere from their journal.
- A dedicated host is decided by a measurement, never by default: `quoting.refresh_delay` (time from a chain update to the quote it produces) is measured under a load test with many open requests during a revaluation storm, against a budget recorded in `benchmarks.md`.
- The exit, if the budget is broken: a `Quoting.Silo` host joining the same Orleans cluster, silo roles, and a placement rule that keeps quoting grains on its pods. Business code does not change; calls to the chains stay grain calls, with one network hop more.

**Consequences.**
- One image and one deployment fewer; quoting and pricing scale, deploy and restart together.
- Revaluation bursts and quote refreshes share CPU and memory. The measurement of item I2 of the architecture improvement plan watches it.
- Splitting later is a hosting change: the boundary between the contexts is already enforced by `tests/Architecture.Tests`.
