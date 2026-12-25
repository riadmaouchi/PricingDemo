# Plan: libraries worth adding (22 December 2026)

A review of current libraries against what the platform needs: real-time desk screens, pricing proven by tests, history for execution and agent work, and delivery. Much of the modern stack is already in place (Orleans 10, Aspire, Dagger, React 19 with its compiler, Vite and Rolldown, Biome, Cilium, Envoy Gateway, Argo CD and Rollouts, Sigstore and SLSA, OpenFeature, MCP, wouter); this plan lists only what would add something, with what each must prove before it stays.

Every adoption keeps the rules of the platform: a decision when it is structuring, budgets measured before and after, the scanners clean, and no code of our own where the library does the job.

## 1. Adopt

| # | Library | Where | What it brings | Acceptance | Effort |
|---|---|---|---|---|---|
| L1 (first suite done: chain grid, shared hub worker and Trusted Types in Chromium and WebKit, `web/browser`; the jsdom suite stays for Stryker and coverage) | **Vitest browser mode** (Playwright provider) | Desk component tests | Component tests in a real browser instead of jsdom: layout, the grid's virtualisation, the shared worker and Trusted Types are tested where they run; the WebKit fault of the shared worker (#474) would have failed a unit test | The `browser` Vitest project runs in Chromium and WebKit; the tests that work around jsdom (grid doubles, `testsReadingTheBrowser`) drop their workarounds; desk test time within the stage budget | 3 d |
| L2 | **QLNet** (the .NET port of QuantLib) | Pricing tests only | An independent oracle for Black-Scholes values and greeks, put-call parity, day counts and calendars, instead of formulas checked against values we computed ourselves | FsCheck properties comparing `Pricing.Entities` with QLNet over generated options within a stated tolerance; QLNet referenced by test projects only (architecture test) | 2 d |
| L3 | **TimescaleDB** on CloudNativePG (ClickHouse if volume outgrows it) | History of spot ticks, option quotes, executable quotes and mark-outs | The market is kept nowhere today. History opens transaction cost analysis, the TWAP and VWAP benchmarks of the hedge by algorithm (A1), real desk days for the agent's replay and evaluation, and backtests of pricing rules | A recorder consuming the conflated market topics (idempotent by venue timestamp, every replica active); retention and compression per table; a day of BTC kept within its storage budget on the workstation; a decision on the store | 5 d |
| L3b | **Apache Parquet** (DuckDB.NET or Parquet.Net to write it) | Archive of the market history beyond its retention, recorded days as test fixtures, analysis outside the platform | Columnar files read whole days at a time, 5 to 10 times smaller than text, readable by DuckDB, Polars and ClickHouse without a database (decision 0054) | A daily export, idempotent by day, written before the retention drops the day and read back by its test; the replay engine (B1) and the backtests load a day from a Parquet fixture in Dagger |
| L4 | **Microsoft.Extensions.AI.Evaluation** | Trader agent, phase 4 | Eval sets, graders and reports from the same stack as the agent, instead of a harness of our own | The phase 4 eval set runs in Dagger against recorded desk days (L3); report per action kept with the CI reports | 2 d |
| L5 | **TanStack Table + TanStack Virtual** | Desk grids (chain, blotter, positions, referential), only if the AG Grid licence is not bought | Headless grids, free, styled with the kit; AG Grid is the largest lazy chunk (255 KB) and its Enterprise licence is still an open question | The chain grid rebuilt with the same behaviour and tests (column groups, forward line, flashes, widths kept); the rendering budget of the streaming chain kept or improved; visual references updated on purpose | 6 d |
| L6 (done with TanStack Table: decision 0062) | **Perspective** (FINOS) | Desk analytics: positions, mark-outs, request history | Set aside after a trial: its viewer runs scripts from `blob:` addresses, which the content security policy of the desk refuses, and weighs 5.4 MB compressed; it works isolated in a frame on a host of its own, which is where the free exploration runs (decision 0063). The request analysis groups with TanStack Table (17.5 KB) | The policy of the desk unchanged, startup budgets unchanged | 1 d |

## 2. Later, when the need appears

| # | Library | When | What it brings |
|---|---|---|---|
| L7 | **Kargo** | Once staging and production run (O2) | GitOps promotion from staging to production with verification steps, in place of the promotion pull request the release job opens (C1) |
| L8 | **TradingView Lightweight Charts** (Apache 2) | When the client site shows price history beyond the 24-hour drawing | Candles, time scale and crosshair for the underlying; uPlot stays for the smile |
| L9 | **Comlink** | With the pricing sheets streamed row by row (desk split plan, decision 6) | Hub messages decoded in a Web Worker with a typed call surface instead of hand-written message passing |
| L10 | **A2A** (Agent-to-Agent protocol) | If the trader agent has to talk to other agents of the desk | Agent interoperability beside MCP, which stays the way tools are offered |

## 3. Considered and set aside

- **Temporal** for parent orders: Orleans grains with reminders already give durable, active-active execution (execution plan, A1).
- **Garnet** in place of Valkey: no bottleneck measured on the stores.
- **WebTransport** in place of SignalR: still experimental in ASP.NET Core; conflation already keeps the desk current.
- **Neural volatility surfaces** (ONNX Runtime, ML.NET): eSSVI is free of static arbitrage by construction and explainable to a trader (decision 0016).

## 4. Order

1. **L1** and **L2**: cheap, and they strengthen the proof at once.
2. **L3**: it unlocks the hedge by algorithm (A1), the agent's evaluation (L4) and execution analysis.
3. **L4** with phase 4 of the agent.
4. **L5** only if the AG Grid licence is not bought; **L6** when the desk asks for analytics.
