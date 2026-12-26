# 0064 — A backtest replays the chain in its own process, through a port of Pricing

**Status.** Proposed on 25 December 2026.

**Context.** The quoting backtest (`QuoteBacktest`, plan item B2) needs what the engine thought a chain was worth when a client asked for a price. That is the chain replay of decision 0057, which lives in Pricing, while the backtests run in `Quoting.Backtester` (decision 0059). A context reaches another only through its `Contracts`. Three ways were open: a replay service of Pricing called over gRPC, valuations recorded every second beside the market, or the replay run inside the backtester.

**Decision.**
- **The replay runs in the process of the backtester.** One request asks for minutes of a whole chain revalued every 250 ms: sending each revaluation over the network costs more than computing it, and one more service would have to be deployed for backtests only. Recorded valuations would only tell what the desk thought with the code of that day.
- **Quoting knows a port of the published language**, `IRecordedChainReplay` in `Pricing.Contracts`, which gives the same `OptionChainTheoreticalValuesUpdate` as a live chain. `Pricing.Adapters` implements it (`AddRecordedChainReplay`), and only the composition root of the backtester names that project, as the silo already does for Quoting.
- **A replay starts two minutes early**, the time after which a silent venue is forgotten, so a price asked at the first instant is valued on every venue, and it lasts at most an hour: the market of the period is held in memory.
- **The chain is the one listed at the time asked**: a listing withdrawn since then still gives its tick, so an expired chain can be replayed.

**Consequences.**
- The backtester carries the Orleans assemblies that `Pricing.Adapters` references; it starts no silo and no client.
- The pricing parameters are those of today, not of the period: their revisions are not published. They matter where the smile or the carry of the market is missing.
- The desk marks of the period are not published either: a replay values at the volatility of the market.
- Only traded requests are replayed: they alone say the side and a price the client accepted. The others are counted. A tighter setting therefore never shows the trades it would have won, only the edge it would have given up.
- The desk of a replay starts flat, whatever it held then.
- At most two hours of market are valued for one answer, read ten minutes at a time to bound the memory; several days are studied in the background (decision 0065).
- The cadence is the one configured for the silo (`Pricing` section), with the same defaults.
