# 0099 — Quoting may have its own silos

**Status.** Accepted on 29 December 2026. Completes [decision 0034](0034-quoting-runs-in-the-pricing-silo.md), which stays the default.

**Context.** Decision 0034 keeps quoting in the pricing silo until a measurement shows contention, and none did. It also described the way out. A desk that must size, restart or isolate its quotes apart from the revaluation of the chains should be able to take it without a development.

**Decision.**

- **A silo has a role**, `Silo:Role`: `PricingAndQuoting` (default), `Pricing` or `Quoting`. The three run the same program and the same image.
- **A silo only declares the grains of its role.** Orleans activates a grain on a silo that declares its class, so nothing else is needed: neither a placement rule nor a project more. Decision 0034 expected both.
- **All the silos form one cluster.** A request reads its chain by the same grain call as before, now always through the network.
- **Only a silo that prices reads the market.** A quoting silo opens no subscription to the ticks.
- **It is off by default**: `services.quotingSilo.enabled` in the chart, `components.quotingSilo` in the Helmfile, `Silo:QuotingOnItsOwn` under Aspire. The settings of the pricing silo reach both.
- Several replicas of each role are active, as everywhere else.

**Consequences.**

- One more deployment and at least two more pods, for a gain that no measurement has shown yet: turn it on for isolation, or after the load scenario of `docs/benchmarks.md` breaks its budget.
- Both roles share the messaging account of the pricing silo and its identity towards the other services. Separating them is possible later; it narrows what each may publish.
- Turning it on restarts the pricing silos without their quoting grains. Requests move to the quoting silos from their journal; until the first of these is ready, no request can be opened or answered. Do it while the desk is halted.
