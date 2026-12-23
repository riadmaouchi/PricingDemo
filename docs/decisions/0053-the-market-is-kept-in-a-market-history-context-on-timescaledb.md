# 0053 — The market is kept, in a market history context on TimescaleDB

**Status.** Accepted by the maintainer on 22 December 2026, as proposed.

**Context.** The platform reads the market and forgets it: venue spot ticks and option quotes are conflated and published as they change, and nothing keeps them. The libraries plan (L3) and the execution plan need a history: the time and volume weighted benchmarks of a hedge worked over time (decision 0052), backtests of quoting rules and hedges (B1 to B4), replayed desk days for the evaluation of the trader agent, and the analysis of what the desk paid against the market. Option quotes change all the time on four venues and thousands of contracts: kept as they arrive they would outgrow the workstation.

**Decision.**
- **A new bounded context, `MarketHistory`**, with its entities, use cases, adapters and a host, `MarketHistory.Recorder`. It reaches the market only through `MarketData.Contracts` and serves its readings through its own contracts (gRPC for the silo and the backtests, REST `market-history.read` for the desk).
- **What is kept:**
  - every venue spot tick (`market-data.venue-spot-ticks`), keyed by underlying, venue and venue timestamp;
  - one sample per option, venue and second of its bid and ask with the sizes shown, its mark price and mark volatility, and the forward the venue quoted with the chain (sizes and forward since 23 December 2026: a replay needs them for the size adjustment and the futures carry), as the venue quoted it (from `market-data.option-chain-quotes`); the best price across venues is a reading. Prices are in dollars: the feeder converts the premiums Deribit quotes in the underlying at its index before publishing them (`DeribitOptionQuotes`). An earlier amendment of this line said they were kept in the premium currency of the venue; that was wrong (corrected on 23 December 2026 while building the replay);
  - the traded volume per venue once the feeders publish it (a later change of `MarketData`).
  Executable quotes, trades and mark-outs stay in RequestHistory and Positions, which already keep them.
- **Every replica active.** Recorders consume as one competing group; the A/B feeders publish each tick twice and every key is unique (a spot tick by underlying, venue and venue timestamp; an option sample by venue, venue symbol and second), so a duplicate insert is ignored (`ON CONFLICT DO NOTHING`), whatever recorder or feeder it came from, and the first quote of each second is the one kept. A recorder holds no state and a recorder down loses nothing the other recorders receive.
- **Store: PostgreSQL with the TimescaleDB extension, on CloudNativePG**, in its own database and schema (`market_history`). Ticks and samples are hypertables partitioned by day, compressed after a day, dropped after 30 days on the workstation and 400 days elsewhere (values per environment). CloudNativePG keeps backups, failover and the runtime role without data definition rights, as for the other databases.
  - The image is ours: the CloudNativePG PostgreSQL image of the pinned major version with the TimescaleDB packages, built by Dagger, pinned by digest, scanned by Trivy like every image (`deploy/postgres-market-history`).
  - TimescaleDB is used under its community licence (compression and retention policies are part of it); the platform hosts it for itself and does not offer it as a service.
  - ClickHouse stays the next step if the volume outgrows PostgreSQL; the readings go through ports, so the store can change without the callers knowing.
- **Readings**: the ticks of an underlying over a period, the samples of a chain over a period, and the time and volume weighted prices of a period, which the hedge order grain reads for its benchmarks instead of its own samples.

**Consequences.**
- One more service, database, pooler, network policies, KEDA scaling on the consumer lag, an image to build and scan, helm-unittest cases, and a storage budget per environment measured on a day of BTC on the workstation.
- The backtests (B1) and the agent evaluation replay days from here.
- Until the feeders publish traded volume, VWAP works as TWAP and POV stays refused (decision 0052).
