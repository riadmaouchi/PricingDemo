# 0059 — Backtests run in a stateless service of their own, not in a replay silo

**Status.** Proposed on 24 December 2026.

**Context.** The execution plan (B4) lets a trader compare hedge settings from the cockpit, and asks that no run weighs on live quoting: it suggested a separate replay silo. Since decision 0057 a replay drives the entities directly, without Orleans. The first hedge backtest (`HedgeBacktestGrain`, read by the MCP tool `backtest_hedge`) ran in the silo that quotes.

**Decision.**
- **A stateless host, `Quoting.Backtester`**, runs the backtests. It reads the market history over gRPC, replays with the code of the live order (`HedgeBacktest`, `HedgeOrder`) and answers. It has no Orleans, no messaging and no database, so it cannot reach a live topic or a grain, and any number of replicas is active.
- **A comparison is one request** (`POST /v1/hedge-comparisons`): one hedge, one recorded period of at most a day (as a live order), one to four settings (TWAP, VWAP, POV with its share). The market is read once for all of them, and nothing is kept.
- **The caller waits for the answer**; the cockpit stays usable meanwhile. A run that takes minutes (quoting rules over several days) will need a job and a kept report: that is decided with it.
- **The recorded spot is kept at one sample per second** when it is read (`RecordedMarketBenchmarks`), the last of each second, so a day holds at most 86,400 samples whatever the number of ticks. A live order reads the price every 10 seconds.
- **Three answers are told apart**: refused by name of the field, a period that was not recorded (no hedge), a history that does not answer (503).

**Consequences.**
- `Quoting` gains its use cases (`CompareHedges`) and adapters (`RecordedMarketBenchmarks`, moved out of the grains, which still use it for the benchmark and the volume profile of live orders).
- The service has its own identity, granted `market-history.read`, and since decision 0064 `request-history.read`, `instruments.read` and `pricing-parameters.read`; the cockpit reaches it through the gateway (`/api/backtests`, traders only, scope `backtests.run`).
- The MCP tool `backtest_hedge` reads it and `HedgeBacktestGrain` left the silo. The token of an assistant is only good for `/mcp` and is never passed on: once the trader role is checked, the gateway calls the service with an identity of its own, `desk-model-context`, granted `backtests.run` only. Its period is now at most a day, as in the cockpit, instead of 31 days.
- That identity exists in Keycloak only: `/mcp` does not sign in with Entra ID yet.
- The time weighted price of a period is computed on one sample per second instead of every tick.
