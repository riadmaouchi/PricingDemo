# Benchmarks

The bytes allocated per operation by each benchmark are a budget checked by CI (`benchmarks/allocation-budget.json`, Dagger function `benchmark-allocation-budget`: +10 % and 64 bytes of tolerance). Times below are dated measurements; comparing them only makes sense on the same machine at rest (see the uncrossed market section: the first tables predate the current smile calibration).

Measured with BenchmarkDotNet 0.16 (`--job short`, `MemoryDiagnoser`) on Apple Silicon, .NET 11.0.0, Release build. Re-run with:

```bash
dotnet run -c Release --project benchmarks/Pricing.Benchmarks -- --filter "*" --job short
```

## Option chain revaluation

Chains of `StrikeCount` strikes, one call and one put per strike.

| Benchmark | 50 strikes | 500 strikes | 2 000 strikes | Allocated |
|---|---|---|---|---|
| `ValueEachOptionIndependently` (baseline, full greeks) | 2.13 µs | 20.94 µs | 83.28 µs | 0 B |
| `RevalueChainSharingTheExpirySlice` | 1.93 µs | 18.97 µs | 76.73 µs | 0 B |

Sharing the expiry slice (square root of time, discount factors) saves about 8 %. The first measurement suggested the opposite because the baseline summed theoretical values only and the JIT removed the greeks: baselines must compute exactly what the candidate computes.

## Revaluation and published update

| Version | 50 strikes | 500 strikes | 2 000 strikes |
|---|---|---|---|
| Before: pricing sheet materialises lines, grain copies them into the update | 3.03 µs · 16.2 KB | 28.8 µs · 160 KB | 135.6 µs · 640 KB (Gen2) |
| After: grain builds the update straight from the sheet valuations | 2.46 µs · 8.0 KB | 23.0 µs · 78.3 KB (no Gen2) | 113.7 µs · 312.8 KB (Gen2) |

Allocations halved; 500-strike chains now stay below the Large Object Heap threshold.

## Trader wire protocol (500 strikes, 1 000 options, MessagePack as SignalR sends it)

| Version | Bytes sent per update | Gateway allocation | Gateway time |
|---|---|---|---|
| Before: full board of line objects on every revaluation | 172.7 KB | 356 KB (Gen2) | 155 µs |
| Columnar snapshot (first message) | 93.3 KB | — | — |
| Delta after a 0.02 % spot move | 47.9 KB | 129 KB | 27 µs |

A spot move changes every displayed value, so deltas save little on the number of options; the gain comes from never resending the chain composition and from the columnar layout. Next candidates, to be measured the same way: `float32` values, viewport-only streaming for very large chains.

## Composite spot in the engine, A/B feeds (2026-11-27)

The composite index moved from the feeder to `UnderlyingGrain` when every feeder replica became active: the engine records each venue tick (newest per venue by venue timestamp) and takes the median of fresh quotes. Previous section, measured on the feeder's `CompositeIndex` (now deleted): `ComputeIndexPrices` 42.5 ns for 2 underlyings × 7 venues, `RecordVenueQuote` 12.5 ns.

| Benchmark (`CompositeSpotBenchmarks`, 1 underlying × 7 venues) | Mean | Allocated |
|---|---|---|
| `ComputeCompositeSpot` | 15.7 ns | 0 B |
| `RecordVenueQuote` (newer tick) | 6.3 ns | 0 B |
| `IgnoreTheSameTickFromTheOtherFeeder` (duplicate from the second feeder) | 3.2 ns | 0 B |

A duplicate from the second feeder costs half of a real tick and allocates nothing, so running two active feeders adds about 3 ns per venue tick to the engine.

## Implied volatility of quoted chains (2026-11-26)

`OptionChainRevaluationBenchmarks`, BenchmarkDotNet short job, Apple Silicon, .NET 11. Each quoted option is inverted three times (bid, mid, ask).

| Strikes (calls + puts) | Inversion, first version | With analytic no-arbitrage bounds and warm start | Quoted revaluation + published update, before | After |
|---|---|---|---|---|
| 50 | 158.7 µs | 7.6 µs | 165.9 µs | 10.6 µs |
| 500 | 1,012.9 µs | 76.7 µs | 1,061.9 µs | 113.7 µs |
| 2,000 | 4,230.7 µs | 320.8 µs | 4,451.9 µs | 457.4 µs |

The inversion allocates nothing in both versions. The first version priced the option twice at the volatility bounds to reject impossible premiums, then started Newton from the Brenner-Subrahmanyam guess; the second checks the closed-form bounds (discounted intrinsic value, discounted spot or strike) and starts from the volatility implied at the previous revaluation, which converges in one or two Newton steps between consecutive ticks.

## Volatility smile calibration (2026-11-26)

`OptionChainRevaluationBenchmarks`, BenchmarkDotNet short job, Apple Silicon, .NET 11. The quoted revaluation now inverts the market, fits an SVI smile on the out-of-the-money mid volatilities (quasi-explicit: linear least squares for level, tilt and wings, Nelder-Mead on shift and curvature, errors weighted in volatility points by the inverse bid/ask spread), adds a kernel-smoothed correction of the residuals so the model follows the market where it is liquid, and values every strike at its own smile volatility. This is a new capability: the numbers record its cost.

On a real Deribit snapshot (BTC 25 Dec 2026, 48 out-of-the-money strikes), SVI alone misses the market by 0.54 vol point RMS and by 0.44 point at the money; with the residual correction the error falls to 0.30 point RMS and 0.04 point at the money.

| Strikes (calls + puts) | Calibration: SVI alone | SVI + correction evaluated per strike | SVI + correction on a 0.01 log-moneyness grid | Quoted revaluation + update: flat volatility | SVI alone | SVI + gridded correction |
|---|---|---|---|---|---|---|
| 50 | 1.3 µs, 2.6 KB | 10.1 µs, 8.6 KB | 7.5 µs, 6.2 KB | 10.6 µs | 15.2 µs | 18.7 µs |
| 500 | 93.6 µs, 23.7 KB | 470.2 µs, 75.4 KB | 175.1 µs, 52.3 KB | 113.7 µs | 199.1 µs | 271.4 µs |
| 2,000 | 785.0 µs, 94 KB | 4,299.5 µs, 298 KB | 1,193.0 µs, 205 KB | 457.4 µs | 1,276.2 µs | 1,605.2 µs |

Evaluating the correction at each strike sums the kernel over every neighbouring residual, which grows with the square of the strike density (the benchmark lists a strike every 50 dollars). Precomputing it once per fit on a grid and interpolating makes each strike constant time: 3.6 times faster at 2,000 strikes. Listed crypto chains have 20 to 150 strikes; at the fixed revaluation rate of 4 per second even the 2,000-strike chain stays under 1 % of a core.

## Smile valued from neighbours, robust refit and market carry (2026-11-26)

Same benchmark. The calibration now fits SVI twice (the second time with Cauchy weights that silence quotes far from the first fit), each quoted strike is valued from its neighbours only (its own quote is left out of the residual correction, so an outlier stands out instead of being absorbed), and the forward and discount factor come from the put-call parity of near-the-money strikes.

| Strikes (calls + puts) | Calibration, previous section | Calibration now | Quoted revaluation + update, previous | Neighbours computed per strike at each revaluation | Neighbour corrections precomputed once per fit |
|---|---|---|---|---|---|
| 50 | 7.5 µs | 18.7 µs | 18.7 µs | 41.9 µs | 31.7 µs |
| 500 | 175.1 µs | 656.9 µs | 271.4 µs | 1,115.2 µs | 801.1 µs |
| 2,000 | 1,193.0 µs | 5,081.1 µs | 1,605.2 µs | 8,414.3 µs | 5,958.4 µs |

The benchmark lists a strike every 50 dollars, so each kernel window holds about 190 neighbours; listed chains (1,000 to 5,000 dollars between strikes, 20 to 150 strikes) hold a handful, which is why the 50-strike row is the realistic one. Precomputing the neighbour correction of every quoted strike once per fit turns the per-strike lookup into a binary search: 29 % faster at 2,000 strikes. At the fixed rate of 4 revaluations per second the dense 2,000-strike chain costs about 2.4 % of a core.

On the real Deribit snapshot (BTC 25 Dec 2026, 70 options quoted on both sides), 2 options sit outside their bid/ask once valued from their neighbours, by about 0.1 volatility point.

## Option quote conflation (`OptionQuoteConflationBenchmarks`)

120 venue chains of 100 options (Deribit, Binance, Bybit, OKX), one publication interval of 250 ms, every venue restamping every quote. Before: a new venue timestamp alone marked the chain changed, so every chain was republished. After: a quote is republished only when its market (bid, ask, sizes, mark, volatility) moves; its latest stamp is kept for the next publication.

| Chains that move | Before | After | Quotes published per interval (before → after) |
|---|---|---|---|
| 0 % | 1.444 ms, 774.64 KB | 1.277 ms, 6.52 KB | 12,000 → 0 |
| 10 % | 1.456 ms, 774.64 KB | 1.303 ms, 77.57 KB | 12,000 → 1,200 |

Measured on the workstation cluster with the four option venues live: market-data-feeder 1.00 → 0.45 core, pricing-silo 0.28 → 0.16 core.

On 15 December 2026 the weekly allocation budget found the book at 2.39 MB per interval: the same-instant ordering of venue updates (`VenueTimeOrder`) compared markets by copying the incoming quote (`with { QuotedAt = … }`) and copied it again to restamp it, twice per ticker. `ListedOptionQuote.HasSameMarketAs` compares the fields instead (a test fails when a field is added without it) and a quote is copied only when its published stamp differs from the venue's. Platform stopped, `--job short`:

| Chains that move | Before | After |
|---|---|---|
| 0 % | 1.997 ms, 2.39 MB | 1.145 ms, 6.57 KB |
| 10 % | 1.978 ms, 2.46 MB | 1.173 ms, 78.13 KB |

The same run found `TraderBoardWireBenchmarks.SendSnapshotThenDisplayedChangesOnly(StrikeCount: 500)` at 364,450 B for a budget of 330,353 B. Measured again at the commit that recorded that budget (1ab1e84), it already allocated 355.91 KB (364,452 B): the budget was recorded wrong, not exceeded, and now holds the measured value.

## Uncrossed pricing market (`OptionChainRevaluationBenchmarks.RevalueQuotedChainAndBuildPublishedUpdate`)

The pricing sheet now keeps, next to the best bid and ask across venues, the market it prices with: the merged market, or the tightest two-way venue when the merged market is crossed; quotes and theoretical value lines carry the venue of their bid and ask. Measured on the same machine with the workstation platform stopped, without and with the change:

| Strikes (calls + puts) | Without | With |
|---|---|---|
| 50 | 27.97 µs | 28.10 µs |
| 500 | 713.85 µs | 715.35 µs |
| 2,000 | 5,310.30 µs | 5,255.72 µs |

No measurable cost. These absolute figures are higher than the earlier tables above because smile calibration (`CalibrateSmileOfTheChain`, unchanged by this work) now measures 597.5 µs at 500 strikes: the earlier tables predate the current smile calibration.

## Desk load (workstation, 2026-11-28)

`mise run desk:load` (`eng/loadTestDeskCommand.ts`, `eng/load-desk.mjs`) opens N SignalR MessagePack connections on the deployed gateway, each subscribed to the next four BTC expiries, and measures the messages received, the longest silence of a stream and the pod consumption (`crictl stats`). One trader session for all: the per-trader rate limits apply to every connection at once.

| Traders | Streams | Messages/s | Worst silence | Failures | Gateway (CPU, memory) | Silo (CPU, memory) |
|---|---|---|---|---|---|---|
| at rest | 0 | 0 | — | — | 0.07 core, 149 MB | 0.25 core, 211 MB |
| 10 | 40 | 165 | 0.8 s | 0 | 0.46 core, 162 MB | 0.75 core, 214 MB |
| 50 | 200 | 1,013 | 1.1 s | 0 | ≤ 0.24 core, 180 MB | ≤ 0.34 core, 224 MB |

**Endurance.** 20 traders and 80 streams for 10 minutes: 161,440 messages, no failure, no reconnection, stable memory (gateway between 178 and 186 MB, silo between 218 and 223 MB). The worst silence of a stream was 6.1 s. It matches machine stalls reported by the silo (".NET Runtime Platform stalled for 2.4 s", 0 s of GC) while Stryker JS ran on the Mac. The same 3-minute test with the Mac at rest stays under 1.8 s. Run load tests without heavy work on the Mac.

CPU sampled by `crictl` is instantaneous and varies between samples; memory is the stable measure.

**Budgets per pod.** The gateway takes about 0.6 MB per trader following four chains. On the workstation (limit 256 Mi), a pod reaches its limit around 150 traders. In staging and production (request 200m and 256 Mi, limit 512 Mi), CPU autoscaling at 70 % adds pods well before the memory limit, around 40 traders per pod. The silo does not depend on the number of traders but on the number of revalued chains: about 220 MB for a 384 Mi limit.

## Feeder memory after a machine stall (workstation, 2026-11-28)

The worker node is paused for 15 s (`podman pause`, what the feeder suffers when macOS starves the VM of CPU), and the container memory is read every second (`crictl stats`, working set). During the pause the kernel keeps receiving the venue feeds. TCP receive buffers (autotuned up to several MB per connection, about fifteen connections) are charged to the pod cgroup.

| Feeder | At rest | Peak after the pause | Limit |
|---|---|---|---|
| Default TCP buffers | 166 MB | 361 MB | 384 Mi (402 MB) |
| Receive buffer capped at 512 KB (`VenueWebSockets`) | 138 MB | 152 MB | 384 Mi |

Before the fix, two VM stalls during Stryker JS had the feeder killed (`OOMKilled`, exit 137). The cap makes TCP flow control slow the sender down instead of piling up obsolete quotes. One reconnection (Binance) in both cases.

## Option tickers read per venue (2026-11-28)

`VenueOptionTickerParsingBenchmarks` (`--job short`, `MemoryDiagnoser`, Apple Silicon) measures what one quote costs from a real message of each venue, from the received JSON to the `OptionQuoteUpdate`. Binance groups every option of an underlying in one message (50 here, cost brought back to one option); the others send one message per option.

| Venue | Time per quote | Bytes allocated per quote |
|---|---|---|
| Binance (`optionMarkPrice`) | 1.30 µs | 748 B |
| Bybit (`tickers`) | 1.68 µs | 880 B |
| OKX (`tickers`) | 1.56 µs | 1,296 B |
| Deribit (`ticker.*.100ms`) | 2.10 µs | 1,504 B |

These allocations are short-lived (generation 0). What weighs on the feeder memory is what the kernel keeps waiting, not this reading cost (see the previous section). The four measures are part of the allocation budget checked by CI.

## JavaScript loaded at desk start (2026-11-28)

Measured by `npm run build` (Vite gzip sizes): the entry point and the modules `index.html` preloads (`modulepreload`), that is what the sign-in page downloads before showing a chain.

| | Entry | React | SignalR | AG Grid | Total at start |
|---|---|---|---|---|---|
| Before | 122.70 KB | 64.95 KB | 23.50 KB | 340.58 KB (preloaded) | 552 KB |
| After | 122.69 KB | 68.26 KB | 23.50 KB | 336.91 KB, loaded with the first grid | 215 KB |

The cause was not code splitting (both grids were already lazy): a `vite.config.js` emitted by a `tsc` without `noEmit` shadowed `vite.config.ts`. Its `grid` group (`/ag-grid/`, no priority) captured the React JSX runtime, which the entry then imported from the AG Grid chunk. `tsconfig.json` now forbids any emission, and the `react`, `realtime` and `grid` groups carry a priority and a test limited to their packages. The startup JavaScript is now budgeted (`web/bundle-budget.json`: 240 KB gzip at start, 360 KB for the largest lazy chunk; 216.7 KB and 325.8 KB on 2026-11-29).

## The client app on its own shell (2026-12-17)

`npm run build`, gzip sizes of the startup JavaScript (`bundle:budget`). The client app stops using the shell of the cockpit (top bar, status bar, favourite tabs, theme switcher) and gets its own small shell; its texts move to `clientMessages`.

| Page | Before | After | Budget |
|---|---|---|---|
| Client app (`client.html`) | 216.8 KB | 206.4 KB | 219 → 208 |
| Cockpit (`index.html`) | 228.9 KB | 231.1 KB | 231 → 232 |

The cockpit runs the same code; it grows because that code leaves the chunk the two pages shared for the cockpit chunk, and gzip compresses two files a little less well than one.

## Side panels and web vitals loaded on demand (2026-12-17)

`npm run build`, gzip sizes of the startup JavaScript of each page (`bundle:budget`). The quote ticket, the option inspector, the opportunity and cross-venue panels and the `web-vitals` library left the startup bundle: the panels load with the first chain shown, `web-vitals` once the desk is rendered (its observers are buffered, so FCP, LCP and TTFB are still measured).

| Page | Before | After | Budget |
|---|---|---|---|
| Cockpit (`index.html`) | 238.5 KB | 228.9 KB | 243 → 231 |
| Client site (`client.html`) | 226.5 KB | 216.8 KB | 227 → 219 |

## SignalR connections of a trader (2026-11-28)

Measured in Chromium by the end-to-end test "the desk keeps one connection to the option chain hub" (`page.on("websocket")`): desk reload, then two chain changes.

| | WebSockets opened to `/hubs/option-chains` | At rest |
|---|---|---|
| Before | 5 (one per chain shown, one for favourites, one for venue health) | 3 + 1 per chain left while it closes |
| After (`optionChainConnection`, `sharedHubConnection`) | 1 | 1 |

Each connection cost the gateway a SignalR context, a share of its per-trader limits and an Orleans subscription. The shared connection closes on `pagehide`, so a reloading page no longer reconnects while it disappears (WebKit then opened a socket closed at once).

## Rendering cost of the chain view (2026-11-28)

Chromium main thread time (`Performance.getMetrics` over CDP, `TaskDuration` over 10 s) on the streaming BTC chain view, 1680 × 1050.

| Style | Tasks | Of which style recalculation |
|---|---|---|
| Redesign, first version (infinite animation of the "Live" dot, transitions on RFS buttons, opportunities and table rows) | 2,541 ms | 369 ms |
| Without the dot animation | 1,885 ms | 263 ms |
| Delivered redesign (static dot, transitions only on hovered controls) | 1,384 ms | 190 ms |
| Floor (every animation and transition disabled) | 1,311 ms | 121 ms |

The browser shares the Mac CPU with the platform VM: the first version raised the VM CPU pressure to 46 % during end-to-end tests. An end-to-end test now fails above 2 s per 10 s.

## Desk main thread: is a worker needed? (2026-11-28)

Chrome CPU profiler (`Profiler` over CDP, one sample every 200 µs) during 10 s of streaming on the BTC Christmas chain, self time aggregated per bundle.

| Item | Time over 10 s |
|---|---|
| Idle | 8,697 ms |
| Browser engine (layout, paint, style) | 544 ms |
| Desk code (components, strike rows, signals, arbitrages, translations) | 379 ms |
| React | 218 ms |
| AG Grid | 99 ms |
| Smile (uPlot and canvas text) | 90 ms |
| SignalR and MessagePack decoding | 13 ms |

A worker could only take decoding and derived computations, at most 1 to 2 % of a core, at the price of cloning every chain state between threads: no worker while these numbers hold. To reconsider for much larger chains, or to share one connection between tabs with a `SharedWorker`.

## Market data serialization (`IntegrationEventSerializationBenchmarks`, 2026-11-28)

One venue `OptionChainQuotesTick`, Apple M (arm64), `--job short`.

| Quotes | Format | Write | Allocated | Read | Allocated | Bytes |
|---|---|---|---|---|---|---|
| 100 | Reflection JSON (current) | 27.5 µs | 38.8 KB | 57.0 µs | 62.2 KB | 23,326 |
| 100 | Source-generated JSON | 32.9 µs | 22.8 KB | 56.7 µs | 62.2 KB | 23,326 |
| 100 | MessagePack | 19.4 µs | 18.4 KB | 32.9 µs | 30.6 KB | 18,765 |
| 300 | Reflection JSON (current) | 83.2 µs | 115.7 KB | 170.4 µs | 187.0 KB | 70,143 |
| 300 | Source-generated JSON | 97.2 µs | 68.6 KB | 205.5 µs | 187.0 KB | 70,143 |
| 300 | MessagePack | 64.2 µs | 55.2 KB | 100.1 µs | 91.6 KB | 56,465 |

Source generation only saves allocations when writing; MessagePack halves CPU and allocations both ways. Proposal: [decision 0009](decisions/0009-messagepack-for-market-data-topics.md).

## Columnar published update (2026-11-28)

`OptionTheoreticalValueLine` (a 168-byte struct) put 1,000 options in one 168,000-byte array: above 85,000 bytes it goes to the Large Object Heap, and every revaluation of a chain of more than 250 strikes triggered Gen2 collections. The update now carries one column per measure (`OptionTheoreticalValueColumns`, one array per measure, none above 85,000 bytes before about 5,300 options); the line stays a view (`LineAt`). The gateway reuses the columns instead of copying sixteen arrays.

| Benchmark | Before | After |
|---|---|---|
| `RevalueAndBuildPublishedUpdate`, 500 strikes | 37.6 µs · 168.5 KB · Gen2 52.6 | 29.2 µs · 158.3 KB · no Gen2 |
| `RevalueAndBuildPublishedUpdate`, 2,000 strikes | 134.8 µs · 673.1 KB · Gen2 96.9 | 112.9 µs · 630.0 KB · no Gen2 |
| `RevalueQuotedChainAndBuildPublishedUpdate`, 500 strikes | 710.5 µs · 284.3 KB · Gen2 51.8 | 708.7 µs · 271.4 KB · no Gen2 |
| `TraderBoardWireBenchmarks.SendSnapshotThenDisplayedChangesOnly`, 500 strikes | 447.9 KB (budget) | 322.6 KB |

(Gen2: collections per 1,000 operations.)

## Vectorized smile calibration (`CalibrateSmileOfTheChain`, 2026-11-28)

The weighted moments and the error of the SVI fit (`SolveWingsFor`, called at every Nelder-Mead step) are computed with `Vector<double>` over columns instead of an array of structs. Measured back to back, scalar then vectorized, Apple M: `Vector<double>` has only two lanes there (NEON 128 bits), an AVX2 processor has four.

| Strikes | Scalar | Vectorized | Allocations |
|---|---|---|---|
| 50 | 16.3 µs | 17.0 µs | 10.1 KB, unchanged |
| 500 | 597.4 µs | 478.6 µs (−20 %) | 87.9 KB, unchanged |
| 2,000 | 4,778 µs | 3,570 µs (−25 %) | 346.3 KB, unchanged |

Next measured candidate: the Gaussian kernel residual correction (`VolatilitySmile.WithCorrectionGrid`), one exponential per neighbour for every point, which makes the calibration grow faster than the number of strikes; to vectorize with `Vector.Exp` over residual columns. Black-Scholes valuation alone (19 µs at 500 strikes, no allocation) is not worth the effort.

## React Compiler (2026-11-29)

React Compiler 1.0 through Babel (`@rolldown/plugin-babel`, `reactCompilerPreset`) memoizes every component and hook automatically. Measured with the A/B bench (`npm run bench:render <baseline build>`): Playwright serves alternately the build without and with the compiler from disk against the same live gateway, four rounds of 10 s on the streaming BTC Christmas chain, Chromium 1680 × 1050, medians.

| Build | Main thread tasks per 10 s | Of which scripts | Startup JavaScript (gzip) |
|---|---|---|---|
| Without compiler | 1,487 ms | 773 ms | 216.7 KB |
| With compiler | 1,320 ms (−11 %) | 623 ms (−19 %) | 230.3 KB (+6 %) |

Scripts were faster in each of the four rounds. Measurements of two deployments taken minutes apart differed by 50 % with the market activity alone, so frontend changes are compared with the A/B bench, never across deliveries. Non-regression: `e2e/render-budget.json` (median of three windows: tasks under 2,000 ms, scripts under 1,000 ms per 10 s; 1,089 and 516 ms measured after delivery) and `bundle-budget.json`.

## Vectorized residual kernel of the smile (2026-11-29)

The Gaussian kernel correction (`VolatilitySmile.WithCorrectionGrid`: one exponential per neighbour for every grid point and every quoted strike) now runs on residual columns rented from `ArrayPool` with `Vector.Exp`; the neighbour window is bounded by two binary searches. Measured back to back with the workstation cluster stopped (a running cluster inflated every time by about 50 %), Apple M, `--job short`.

| Benchmark | Strikes | Scalar | Vectorized | Allocations |
|---|---|---|---|---|
| `CalibrateSmileOfTheChain` | 500 | 480.5 µs | 359.6 µs (−25 %) | 87.9 KB, unchanged |
| `CalibrateSmileOfTheChain` | 2,000 | 3,571 µs | 2,583 µs (−28 %) | 346.4 KB, unchanged |
| `RevalueQuotedChainAndBuildPublishedUpdate` | 500 | 599.1 µs | 485.3 µs (−19 %) | 271.5 KB, unchanged |
| `RevalueQuotedChainAndBuildPublishedUpdate` | 2,000 | 4,100 µs | 3,147 µs (−23 %) | 1,096.9 KB, unchanged |

A first version built the columns with `new` on every fallback call: the intermediate smile of a calibration, without residuals yet, rebuilt three empty arrays for every point and doubled the allocations (87.9 → 170.1 KB). Without residuals the correction is zero, and the columns are pooled.

## Request for stream persistence (`QuotingPersistenceBenchmarks`, 2026-11-29)

Each new quote version persisted the whole request as one JSON snapshot holding every decision (up to 100), up to four times a second per open request. The request now lives in an Orleans journal (`DurableGrain`): the request without its decisions is set, and only the decisions recorded since the last write are appended.

| Decisions | Whole snapshot (before) | Journal write (after) |
|---|---|---|
| 10 | 1,913 bytes · 1.43 µs | 752 bytes · 0.61 µs |
| 50 | 7,073 bytes · 4.98 µs | 752 bytes · 0.61 µs |
| 100 | 13,523 bytes · 9.15 µs | 752 bytes · 0.61 µs |

Allocations of the journal write are 4 % to 25 % of the snapshot ones. Measured in Dagger (the CI environment): 1,200 B per journal write whatever the history, against 4,784, 17,344 and 33,048 B for the whole snapshot with 10, 50 and 100 decisions; these six figures were added to `benchmarks/allocation-budget.json` (new benchmark, no other budget changed). The Redis journal provider compacts the journal into a snapshot past its threshold.

## Desk load with k6 (workstation, 2026-11-29)

`mise run desk:load` now runs k6 (`web/load/deskTraders.ts`): every simulated trader is a distinct Keycloak account (`load-trader-001`…`200`) signing in through the real OIDC flow, with its own BFF session and its own SignalR MessagePack connections. Each one streams three BTC chains in 90 s sessions; one in four requests a price every 10 s, hitting one request in two and cancelling the other. Traders join over 60 s. The earlier Node script shared one session among every connection.

| Traders | Result | Sign-in p95 | First snapshot p95 | Update gap p99 | First quote p95 | Acceptance p95 | Accepted | Gateway memory | Silo memory |
|---|---|---|---|---|---|---|---|---|---|
| 50 (120 s) | pass | 156 ms | 31 ms | 489 ms | 50 ms | 17 ms | 100 % | 177 → 192 MB | 283 → 286 MB |
| 100 (60 s) | pass | 1.36 s | 167 ms | 501 ms | 350 ms | 200 ms | 100 % | — | — |
| 200 (180 s) | fails | 9.1 s | 5.1 s | — | 39 s | 13.8 s | 90 % | OOM-killed at 256 Mi | 289 MB |

Board messages are 11.5 KB median, 14.7 KB at p95: about 130 KB/s per trader following three chains, 12 MB/s for 100 traders.

**Load generator.** A first run at 100 traders failed with 172 failures and a first quote at 32 s while the gateway and the silo stayed under 0.3 core: k6 used 3.5 to 7 of the 10 cores of the Mac to decode the measures of every board message in JavaScript and starved the VM (load average 26 on 8 vCPU). Skipping the values a simulated trader does not read brought the same run to zero failure and a first quote at 350 ms. k6 still takes about 5 cores for TLS and WebSocket frames at 100 traders.

**Limit.** At 200 traders the single workstation gateway is OOM-killed (256 Mi); staging and production autoscale the gateway. The bug of requests left `Streaming` after their expiry was found by this run (see the pitfalls).

**Non-regression.** `web/load/load-budget.json` holds about three times the 100-trader figures (sign-in 4 s, first snapshot 1 s, update gap p99 2 s, board message p95 16 KiB, first quote 1.5 s, acceptance 1 s, accepted 95 %), and any failure or sequence break fails the run.

## Footprint at rest after MessagePack and the request journal (workstation, 2026-11-29)

`mise run platform:footprint` (twelve `crictl` samples over a minute, median) against `deploy/footprint-budget.json`, recorded the same morning before MessagePack on market data topics, the request journal and Trusted Types. Pods restarted three minutes before the measure.

| Container | Budget (CPU, memory) | After (CPU, memory) |
|---|---|---|
| market-data-feeder | 0.258 core, 139.5 MiB | 0.208 core, 145.8 MiB |
| pricing-silo | 0.092 core, 200.0 MiB | 0.065 core, 223.2 MiB |
| gateway | 0.008 core, 117.6 MiB | 0.013 core, 132.1 MiB |
| instruments-api | 0.008 core, 120.2 MiB | 0.009 core, 114.2 MiB |
| positions-api | 0.013 core, 111.2 MiB | 0.006 core, 127.0 MiB |
| pricing-parameters-api | 0.008 core, 111.4 MiB | 0.007 core, 123.3 MiB |
| web | 0.000 core, 7.4 MiB | 0.000 core, 7.5 MiB |

Every container stays within its budget (+15 % + 16 MiB, CPU ×1.5 + 0.05 core). The silo takes 23 MiB more (journaling and MessagePack libraries); the feeder 6 MiB more. CPU sampled at an instant varies by tens of percent between runs: no gain is claimed from the lower CPU figures.

Measured on pods that had just been through the load tests, the gateway held 191 MiB and instruments-api 157 MiB (5 hours of uptime) with unchanged images: .NET keeps its heap after a peak. Compare footprints on freshly restarted pods only.

## Hedged forwarding across the datacenter link (workstation, 2026-11-30)

ADR 0013 measured on the workstation NATS with the edge enabled for the test, one feeder pair, the nine crypto underlyings, from the NATS monitoring endpoint (`/connz?subs=detail`, two readings 30 s apart).

| Subject | Received by | Rate |
|---|---|---|
| `market-data.option-chain-quotes.pNNN` (64 partitions) | each edge member | 772 msg/s: two copies per chain and round |
| `market-data.option-chain-quotes` (the topic crossing the link) | pricing | 370 msg/s |

0.48 message crosses the link per copy published: one per round, as without duplicates. The desk kept its quotes (smoke test; a live BTC chain received 57 deltas in 15 s, longest gap 0.4 s, spot fresh).

On a real NATS and Valkey (`OptionChainQuotesEdgeTests`): 24 chains for 16 rounds, 768 copies published, 384 crossings, each round exactly once, before and after the responsible member stopped; with the cover removed on purpose the test fails.

The edge stays off on the workstation (`services.marketDataFeeder.edge.enabled`): one datacenter, nothing to save.

## Kafka acknowledgement: stored offsets instead of one commit per message (2026-12-01)

`A_competing_consumer_keeps_up_with_a_burst_because_acknowledging_never_waits_for_the_broker` (300 durable messages consumed and acknowledged, Testcontainers on the workstation Mac):

| Transport | One synchronous commit per message | Offset stored, committed every second |
|---|---|---|
| Event Hubs emulator 2.2.1 | over 30 s (failed) | 8.6 s |
| Redpanda v26.3.1 | under 30 s | 2.8 s |

Under Aspire on the emulator, pricing consumed about 2 messages per second per topic before (committed offsets read twice 60 s apart: 85 then 203 for 2,001 spot ticks published) and no theoretical value reached the desk; after, it follows the feeders (1,441 of 1,441 spot ticks, chains within one second of commits) and a BTC chain received 39 deltas in 20 s, longest gap 1 s (NATS on the same machine: 77, 0.5 s).

## Native AOT feeder (workstation, 2026-12-01)

Same delivery path, same measurement (`StatefulSet` restarted, readiness from pod status, application start from the timestamped log, one minute of warm-up then 24 samples of `crictl stats` 5 s apart), one hour apart on the same cluster, 2 replicas.

| Per replica | JIT (`aspnet` chiseled composite) | Native AOT (`runtime-deps` chiseled) |
|---|---|---|
| Memory, mean | 160.3 MiB | 134.9 MiB (−16 %) |
| Memory, peak | 163.2 MiB | 145.3 MiB (−11 %) |
| Container start to application started | 1.2–1.8 s | 0.95–0.99 s |
| Start to ready (probe period) | 3 s | 2 s |
| CPU, mean | 0.305 core | 0.337 core (within the variation of venue traffic between runs) |
| Compressed image | 70.4 MB | 66.0 MB |

No CPU gain is expected: Native AOT has no dynamic PGO. The gain is memory and start-up, which matters for 8 feeders relaying 1.2M options.

Generated MessagePack formatters write the same bytes as the contractless resolver (`MarketDataWireCompatibilityTests`); generated JSON contexts write the same JSON as the reflection serializer (`DurableEventWireCompatibilityTests`).

## Feed sharing load on Valkey (workstation, 2026-12-01)

`INFO commandstats` of the claims Valkey read twice 60 s apart, one feeder pair (2 replicas), 9 instrument feeds:

| Command | Per second | Meaning |
|---|---|---|
| `EVALSHA` | 1.75 | lease renewal, one script per feeder and second |
| `GET`, `PEXPIRE` (inside the script) | 15.75 each | 9 feeds renewed by each member (owner check, then expiry) |
| `MGET` | 1.75 | full read of the claims, once per second per feeder |

Projection for 1.2M equity options (about 6,000 feeds after splitting giants, 4 pairs, 8 feeders), with 1,000 keys per command: 48 `MGET` per second reading about 48,000 keys, and about 6,000 owned-feed renewals per second in about 16 scripts. A single Valkey serves above 100,000 simple operations per second, so feed sharing stays well below a tenth of it.

## Generated MessagePack formatters (2026-12-01)

`IntegrationEventSerializationBenchmarks`, contractless resolver against the formatters generated for Native AOT (decision 0015):

| Chain of | Serialize, contractless | Serialize, generated | Deserialize, contractless | Deserialize, generated |
|---|---|---|---|---|
| 100 quotes | 21.3 µs · 18.4 KB | 21.9 µs · 18.4 KB | 32.0 µs · 30.6 KB | 31.5 µs · 30.6 KB |
| 300 quotes | 62.6 µs · 55.2 KB | 62.0 µs · 55.2 KB | 98.3 µs · 91.6 KB | 99.8 µs · 91.6 KB |

Same cost, same bytes: the generated formatters only remove the code built at run time that Native AOT cannot run. Their allocations are in `benchmarks/allocation-budget.json`.

## Volatility surface calibration (2026-12-02)

`VolatilitySurfaceBenchmarks.CalibrateTheSurfaceOfAnUnderlying`, 50 strikes per expiry.

| Expiries | SSVI, three global parameters (2026-12-01) | eSSVI, slice by slice within the arbitrage bounds |
|---|---|---|
| 4 | 2.1 ms · 86 KB | 0.16 ms · 77 KB |
| 12 | 7.7 ms · 167 KB | 0.29 ms · 161 KB |

Live accuracy of every model measured in shadow is in decision 0016.

## Desk fair price in the published update (GitHub runner, 2026-12-07)

`OptionChainRevaluationBenchmarks`, allocations per revaluation measured by the weekly CI run (4 vCPU, times not comparable with the workstation). The update carries two more columns since decision 0022: desk fair value and desk volatility, one `double` per option each.

| Strikes (options) | Revalue and publish, before → after | Quoted chain, before → after | Expected (2 × options × 8 B) |
|---|---|---|---|
| 50 (100) | 17,234 → 19,048 B | 27,771 → 29,640 B | 1,600 B plus array headers |
| 500 (1,000) | 162,130 → 178,344 B | 277,955 → 294,112 B | 16,000 B |
| 2,000 (4,000) | 645,130 → 709,344 B | 1,123,174 → 1,187,368 B | 64,000 B |

The growth is exactly the two columns (+10 % on a bare revaluation, +6 % on a quoted chain); every array stays below the Large Object Heap threshold up to about 5,300 options. Budget recorded with these values.

## Desk fair with active marks (workstation, 2026-12-16)

`OptionChainRevaluationBenchmarks`, BenchmarkDotNet short job on the Mac (arm64, Podman machine running, times indicative only). With marks, every revaluation values each option a second time, at its desk volatility (audit 2026-12-03, finding I16).

| Strikes (options) | Desk fair alone, marks set | Quoted chain without marks | Quoted chain with marks | Allocated, both |
|---|---|---|---|---|
| 50 (100) | 3.8 µs, 0 B | 45.7 µs | 49.6 µs | 29,832 B |
| 500 (1,000) | 30.5 µs, 0 B | 772 µs | 813 µs | 294,304 B |
| 2,000 (4,000) | 116 µs, 0 B | 5.4 ms (± 9.1 ms) | 5.2 ms (± 2.6 ms) | 1,187,560 B |

The second valuation is allocation-free and costs about 30 ns per option, at most a few percent of a quoted revaluation dominated by the implied volatilities and the smile; at 2,000 strikes the gap is below the noise of the short job. The two benchmarks join the allocation budget (`ValueTheDeskFairWithMarks` at 0 B, `RevalueQuotedChainWithDeskMarksAndBuildPublishedUpdate` at the bytes above), so a desk fair that starts allocating fails the weekly `benchmarks` group.

## Startup budgets after the cockpit and client gap items (18 December 2026)

`npm run build`, gzip sizes of the startup JavaScript (`bundle:budget`). The request inbox, the one-click pass with its preset reasons and arrival notifications, the payoff preview, the countdown ring and trade receipt, the client theme toggle and the frozen board added 0.8 KB to the cockpit and 0.5 KB to the client since the last budget; the Dagger build measured 0.4 to 0.5 KB above the same build on the Mac (232.0 and 208.1 KB against 231.5 and 207.7 KB), so both pages crossed their budget with no new dependency.

| Page | Before | After | Budget |
|---|---:|---:|---:|
| `index.html` (cockpit) | 230.7 KB | 231.5 KB (232.0 KB in Dagger) | 232 → 234 KB |
| `client.html` (client site) | 207.2 KB | 207.7 KB (208.1 KB in Dagger) | 208 → 210 KB |

The client site still holds no cockpit code (`bundle:client-leaks`). Bringing the client page towards 120 KB stays item K8 of the UI plan, with the npm workspaces of E4.

## Command palette and the startup bundle (19 December 2026)

`npm run build`, `bundle:budget`. The palette (Cmd+K) is loaded on first use, but its first version used `CommandDialog` from the vendored `command.tsx`, which the underlying picker loads at start: Radix Dialog followed it into the startup JavaScript of both pages (cockpit 234.2 KB, over its 234 KB budget). The palette now composes `Dialog` and `Command` in its own lazy chunk and `CommandDialog` is gone from `command.tsx`.

| Page | main | First palette | Palette with its own dialog |
|---|---:|---:|---:|
| `index.html` startup | 231.8 KB | 234.2 KB | 233.1 KB |
| `client.html` startup | 207.4 KB | 209.3 KB | 208.4 KB |

The remaining kilobyte is Radix internals shared by the popover (at start) and the dialog (lazy), now in a chunk of their own; both pages stay within their budgets.

## Client site without AG Grid (19 December 2026)

`npm run build`, `bundle:budget` and `bundle:client-leaks`. The trade view of the client site shows a light chain (`SimpleChain`, a plain table) instead of the cockpit board and its AG Grid, which the client page no longer reaches at all.

| Page | Before | After |
|---|---:|---:|
| `client.html` startup JavaScript | 207.4 KB gzip | 203.6 KB gzip |
| Chunks reachable from `client.html` | 26 | 15 |
| `index.html` (cockpit) startup JavaScript | 231.6 KB gzip | 230.2 KB gzip |

Measured again once merged after the command palette (which moved Radix internals into a shared chunk): `client.html` 204.8 KB with 17 chunks, `index.html` 232.0 KB. The budgets stay at 234 and 210 KB; the client page towards 120 KB remains item K8 of the UI plan.

## A request watches only its legs (19 December 2026)

`dotnet run -c Release --project benchmarks/Pricing.Benchmarks -- --filter "*RequestChainWatch*" --job short`, Orleans serializer. A request for stream received every update of its whole chain, then looked its legs up in it; it now watches only the options of its legs (`IOptionChainGrain.WatchOptionsAsync`, `OptionTheoreticalValueColumns.Only`).

| Options in the chain | Bytes per update, whole chain | Bytes per update, legs only | Time | Allocated |
|---:|---:|---:|---:|---:|
| 200 | 39,430 | 403 | 19.2 µs → 0.94 µs | 43.2 KB → 4.8 KB |
| 1,000 | 196,230 | 403 | 178.4 µs → 1.07 µs | 215.2 KB → 4.8 KB |

At 1,000 options and 100 open requests on a chain, each revaluation used to send about 19.6 MB to the requests; it now sends about 40 KB. The budgets of the four benchmarks are recorded in `benchmarks/allocation-budget.json`.

## The blotter sends each trader only what changed (19 December 2026)

`dotnet run -c Release --project benchmarks/Pricing.Benchmarks -- --filter "*BlotterChanges*" --job short`, Orleans serializer. The desk grain sent its whole blotter to every trader at each change of any request; it now sends a snapshot once, then only the requests that changed and those it forgot (`IQuoteBlotterGrain.WatchChangesAsync`, `BlotterChangesMessage`, merged by the desk in `blotterChanges.ts`).

| Requests on the blotter | Bytes per change, whole blotter | Bytes per change, one request | Time | Allocated |
|---:|---:|---:|---:|---:|
| 50 | 11,935 | 281 | 7.2 µs → 0.22 µs | 15.8 KB → 312 B |
| 200 | 47,772 | 281 | 33.9 µs → 0.22 µs | 77.6 KB → 312 B |

The same holds on the SignalR hop to the browser, where each change carried every row as MessagePack. The budgets of the four benchmarks are recorded in `benchmarks/allocation-budget.json`.

Budget recorded again on 19 December 2026: each request view now carries the desk greeks if the client buys (`DeskDollarDeltaIfClientBuys`, `DeskVegaIfClientBuys`, two decimals), so one changed request takes 317 bytes instead of 281 and allocates 344 B instead of 312 B, and the whole blotter of 50 requests 17,560 B instead of 15,760 B (200 requests: 84,776 B instead of 77,576 B).

## Pickers, markets and notifications loaded on demand (19 December 2026)

`npm run build`, `bundle:budget` (gzip, startup JavaScript). The client site started with sonner (toasts), `cmdk` and the Radix popover of the underlying picker, the markets view and the tooltip provider, none of which its first screen needs: the client shell drops the tooltip provider (no client screen shows a tooltip) and loads the markets view, the underlying picker and the toaster on demand; the cockpit loads its markets view, its top-bar picker and its toaster the same way, so the chunks the client split off do not add their gzip overhead to the cockpit's start. A chunk group gathering them was tried and dropped: it pulled their dependencies (i18next, react-query, Radix) into a 92.7 KB chunk both pages loaded at start.

| Page | Before | After |
|---|---:|---:|
| Client (`client.html`) | 205.2 KB | 181.5 KB |
| Cockpit (`index.html`) | 233.1 KB | 225.3 KB |

Budgets lowered to 184 KB and 227 KB. A toast fired before the toaster has loaded (the first moments after start) is not shown; none is fired before a user action today.

The expired expiries menu of the expiry strip was the last popover the client loaded at start, and with it Radix Popover, floating-ui and the `cn` class merger (10.4 KB alone): the menu now loads on demand (`ExpiredExpiries`), behind a disabled copy of its button (`ExpiredExpiriesTrigger`). Client 181.5 → 160.8 KB, cockpit unchanged (225.2 KB, it shows popovers elsewhere at start); client budget lowered to 163 KB. What remains at the client start is React DOM (62.8 KB), i18next (15.8 KB), SignalR (15.7 KB), TanStack Query (13.8 KB) and MessagePack (5.6 KB), shares estimated from the source maps.

## Quote request hub through the shared worker (19 December 2026)

`npm run build` then `npm run bundle:budget`, same machine, same lock file.

| Page | `main` | With the quote request hub in the shared worker |
|---|---:|---:|
| Cockpit (`index.html`) | 226.8 KB | 227.0 KB |
| Client (`client.html`) | 161.7 KB | 161.9 KB |

The worker builds every hub a tab may ask for, so the builder of the quote request hub moved next to the option chain one, in the startup chunk of the cockpit (+0.2 KB). The cockpit budget moves from 227 to 228 KB; the client page stays within its 163 KB.

## Requests during a revaluation storm (19 December 2026)

`PRICING_LOAD_SCENARIO=1 dotnet test tests/Pricing.Grains.Tests -- --filter-class "*RefreshDelayUnderLoadTests"` (skipped otherwise; `PRICING_LOAD_REPORT=<file>` keeps the line). Two silos of the grain test cluster on the Mac, the test settings (revaluation every 50 ms, request refresh every 50 ms): one chain of 200 options, 100 requests for stream open on it, the spot moved every 5 ms for 20 s; the delays are `quoting.refresh_delay` (decision 0034) and `pricing.chain.revaluation.duration`.

| Run | Spot moves | Quotes | Refresh delay p50 / p95 / p99 | Revaluation p50 / p95 |
|---|---:|---:|---|---|
| 1 | 3,568 | 26,627 | 1.3 / 8.2 / 9.3 ms | 0.16 / 0.35 ms |
| 2 | 3,488 | 26,383 | 1.9 / 10.0 / 11.9 ms | 0.20 / 0.35 ms |
| 3 | 3,546 | 26,551 | 1.3 / 8.4 / 9.5 ms | 0.16 / 0.34 ms |

Budget: refresh delay p95 under 25 ms, asserted by the scenario. Requests follow their chain within a fraction of the revaluation interval and the chain revalues in under half a millisecond: quoting shows no contention with pricing in one silo, so item I3 (a dedicated quoting silo) is not needed and decision 0034 stands. Measured in process, it says nothing of the network hop a split would add; rerun it before any change of placement.


## Chain board menus load on demand (19 December 2026)

`npm run build` then `npm run bundle:budget`, same machine, same lock file.

| Page | `main` | With the three menus loaded on demand |
|---|---:|---:|
| Cockpit (`index.html`) | 227.7 KB | 223.0 KB |
| Client (`client.html`) | 162.1 KB | 162.2 KB |

The chain board imported Radix Popover statically for three menus (chain columns, spot index, pricing parameters), so the popover chunk and the venue health query loaded with the cockpit. Each menu is now its own lazy module behind a disabled copy of its button (`ChainColumnsMenu`, `SpotIndexMenu`, `PricingParametersMenu`). The cockpit budget goes from 228 to 224 KB. Radix Popper still loads at start for the theme switcher (Radix Select) and the tooltip provider.

## The unused tooltip provider leaves the cockpit (19 December 2026)

`npm run build` then `npm run bundle:budget`, same machine, same lock file.

| Page | `main` | Without the tooltip provider |
|---|---:|---:|
| Cockpit (`index.html`) | 223.5 KB | 222.6 KB |
| Client (`client.html`) | 162.3 KB | 162.3 KB |

The desk shell wrapped every view in the Radix `TooltipProvider` although no Radix tooltip is used anywhere (the grids use AG Grid tooltips), so the Radix tooltip module loaded with the cockpit. The provider and the vendored `components/ui/tooltip.tsx` are gone. Making the theme switcher lazy was tried too and dropped: the new chunk boundaries made the client page heavier (163.7 KB).

## SignalR loads with the first hub connection (19 December 2026)

`npm run build` then `npm run bundle:budget`, same machine, same lock file, `main` at b2d4745.

| Page | `main` | SignalR on demand |
|---|---:|---:|
| Cockpit (`index.html`) | 222.9 KB | 200.4 KB |
| Client (`client.html`) | 162.6 KB | 140.0 KB |

The option chain and quote request hubs imported their builders statically, and the shared connection imported the `HubConnectionState` enumeration as a value, so SignalR and its MessagePack protocol (about 22 KB gzip) loaded with every page, the sign-in page included. Hub paths now live in `realtime/hubPaths.ts`, the builders are imported when a hub first connects (`sharedHubConnection` accepts a builder that resolves later), and the disconnected state is compared as its wire string. The first connection fetches that chunk once, in parallel with the first data. Budgets lowered to 202 KB (cockpit) and 141 KB (client).

## The signed-in client site loads beside the sign-in page (19 December 2026)

`npm run build` then `npm run bundle:budget`, same machine, same lock file, on top of the lazy SignalR change.

| Page | Before | Signed-in client on its own chunk |
|---|---:|---:|
| Client (`client.html`) | 140.0 KB | 108.3 KB |
| Cockpit (`index.html`) | 200.4 KB | 201.2 KB |

`ClientShell` now holds only the session check, the splash and the sign-in page; everything a signed-in client sees (navigation, chain, expiry strip, Radix toggle groups, hubs, tickets) moved to `ClientDesk`, whose import starts when the page loads, in parallel with the session request, instead of being preloaded before the first render. A signed-in client downloads the same bytes; the splash and the sign-in page no longer wait for them. What remains at start is React DOM (62.7 KB), i18next and react-i18next (17.9 KB), TanStack Query (15.0 KB), the class merger (10.2 KB) and the shared messages (4.0 KB), shares estimated from the source maps. The cockpit gains 0.8 KB from the new boundaries of shared chunks, within its 202 KB budget. Client budget lowered to 110 KB, under the 120 KB target of K8.

## The texts of the signed-in client site load with it (20 December 2026)

`npm run build` then `npm run bundle:budget`, same machine, same lock file, `main` of 20 December.

| Page | Before | Client texts with the signed-in site |
|---|---:|---:|
| Client (`client.html`) | 109.5 KB | 108.6 KB |
| Cockpit (`index.html`) | 200.5 KB | 200.5 KB |

Every client text (`clientMessages`) was given to `startDesk` and loaded with the sign-in page, so each client feature added to the startup of the page that only signs in. The texts are now added when the signed-in client site (`ClientDesk`) loads (`addClientMessages`), like the workspace texts; the sign-in page needs none of them. The gain grows with every client feature, which now adds to the lazy chunk only.

## The texts of the cockpit views opened on demand load with them (20 December 2026)

`npm run build` then `npm run bundle:budget`, same machine, same lock file, `main` of 20 December.

| Page | Before | View texts with their views |
|---|---:|---:|
| Cockpit (`index.html`) | 201.2 KB | 195.9 KB |
| Client (`client.html`) | 108.9 KB | 108.9 KB |

The texts of the blotter, positions, pricing sheets, parameters and marks, risk strip and automatic pricing rules (21 of the 27 KB of cockpit texts) were loaded with the cockpit although those views are lazy chunks; each feature added there pushed the startup towards its 202 KB budget (201.4 KB on the branch of #361). They now live in `cockpitViewMessages`, added when one of those views loads (`addCockpitViewMessages`), as the workspace and client texts already are.

## The texts of requests for a price load with the components that use them (20 December 2026)

`npm run build` then `npm run bundle:budget`, same machine, same lock file, `main` of 20 December.

| Page | Before | Quote texts on demand |
|---|---:|---:|
| Client (`client.html`) | 109.0 KB | 106.6 KB |
| Cockpit (`index.html`) | 196.0 KB | 193.6 KB |

The `quotes` texts (a third of the shared texts) were part of the messages both pages load at startup, although only lazy components read them: the ticket, its payoff, its notices, the blotter, the grid and the inspector. They now live in `quoteMessages`, added when one of those modules loads (`addQuoteMessages`); the built startup chunks of both pages were checked to read no `quotes.` key before the move.

## Header popovers and parameter notices load when used (22 December 2026)

`npm run build` then `npm run bundle:budget`, same machine, same lock file, `main` of 22 December. The signed-in client site (`apps/client/src/client/ClientDesk.tsx`, loaded beside the sign-in page) is now budgeted like a page: its chunk and everything it imports statically.

| Page | `main` | Popovers and notices on demand |
|---|---:|---:|
| Cockpit (`index.html`) | 190.1 KB | 160.6 KB |
| Signed-in client (`ClientDesk.tsx`) | 179.5 KB | 158.3 KB |
| Client sign-in (`client.html`) | 107.3 KB | 107.3 KB |

The glossary, the notification bell and the account menu were the only popovers a signed-in client met at start, and with them came Radix Popover, floating-ui, the dismissable layer, focus scope and scroll lock (20.6 KB gzip). Each header button is now a plain button (`GlossaryTrigger`, `NotificationTrigger`, `AccountTrigger`) whose popover loads on the first click, warmed by a pointer over it or the keyboard focus, and opens as it arrives (`defaultOpen`); the account menu is the same component in the cockpit. The cockpit also loaded sonner (9.1 KB) at start for the notices of the pricing parameters panel only: they go through `toastOnDemand`, which loads sonner with the first notice, as the toaster already was. What remains at the signed-in client start beyond the sign-in page is its own code and texts (17 KB), the expiry strip with Radix Toggle Group and TanStack Query (12.5 KB) and the class merger of the kit buttons (11.7 KB). Budgets: cockpit 202 → 163 KB, signed-in client 161 KB (new).

## DOM environment of the desk tests: jsdom against happy-dom (20 December 2026)

`npx vitest run --project browser` (513 tests that read the DOM), same machine, `jsdom` 31.3.0 against `happy-dom` 21.0.4, alternated three times.

| Round | jsdom | happy-dom |
|---|---:|---:|
| 1 | 15.0 s | 18.3 s |
| 2 | 15.6 s | 14.9 s |
| 3 | 15.3 s | 10.2 s |

Every test passes under both. jsdom is steady around 15 s; happy-dom swings from 10 to 18 s, so no gain can be claimed. The desk keeps `jsdom`; measure again on a quiet machine before revisiting.

Views and chains get addresses (`/chain/BTC/2026-12-25`, `/requests`, `/trade/ETH`…) through wouter (3.13, 2.4 KB gzip) and its `regexparam` patterns. React Router 8 was tried first and measured 13 KB gzip at the start of every page for the same use, the machinery of its data routers included, and was dropped. Measured with `npm run build` then `npm run bundle:budget`, 22 December: cockpit 162.3 → 164.7 KB (budget 163 → 167), client sign-in 107.4 KB unchanged, signed-in client 158.5 → 160.1 KB within its 161 KB.

## Replay of a hedge on a recorded period (24 December 2026)

`HedgeBacktestBenchmarks.ReplayATwap`: one spot per second, one slice every 10 seconds, `--job short`, Apple Silicon, same machine at rest.

| Period | Before | After |
|---|---:|---:|
| 1 hour | 726 µs, 689 KB | 150 µs, 658 KB |
| 24 hours | 344 ms, 15.3 MB | 5.1 ms, 14.6 MB |

Each slice searched the whole period for the last price; the replay now moves forward through the prices once.

## A round of quotes sent together (`PublicationRoundBenchmarks`, 29 December 2026)

A feeder publishes the chains that changed every 250 ms. It waited for the answer to each message before sending the next: harmless with core NATS, which answers nothing, but Kafka and Event Hubs acknowledge every message. The broker is simulated, answering after 5 ms (about 6 ms with the timer), for 40 changed chains.

| Version | Time | Allocated |
|---|---|---|
| Before: each chain waits for the answer to the one before | 247 ms | 11.0 KB |
| After: the first alone, then all the others together | 12.4 ms | 16.4 KB |

The first message leaves alone so that an unreachable broker is asked once per round, as before. The answer time of a real Event Hubs namespace is still to be measured.

## What one desk grain can take (`DeskFollowingBenchmarks`, `DeskRiskBenchmarks`, 29 December 2026)

One grain follows every request and decides on the risk of every trade. The question was whether it limits the desk (short job, workstation cluster stopped).

| Work | Size | Time | Allocated |
|---|---|---|---|
| Record a price and tell one trader what changed | 200 requests | 4.7 µs | 11.0 KB |
| | 2,000 requests | 47 µs | 84.6 KB |
| Count the open requests of a client before admitting one | 200 requests | 0.4 µs | 40 B |
| | 2,000 requests | 5.0 µs | 40 B |
| Decide whether a trade is within the stress limit | 100 options held | 42 µs | 39.2 KB |
| | 1,000 options held | 367 µs | 74.4 KB |

Writing the state was measured apart, on a small silo of its own whose store answers in 5 ms (not kept in the repository). Orleans groups the writes asked for while one is under way: 100 or 1,000 changes arriving together cost two writes, and the slowest waited 13 ms. The desk stays one grain ([decision 0102](decisions/0102-the-desk-stays-one-grain.md)).

## Smile chart kept when the spot moves (2026-12-30)

The smile chart was destroyed and made again at every move of the spot, because the line of the spot was drawn from a value the effect creating the chart depended on. The drawing now reads the spot through a ref. Measured with the A/B bench (`npm run bench:render`) on the live market of a developer's machine, four alternate rounds of 10 s, Chromium 1680 × 1050, medians.

| Build | Main thread tasks per 10 s | Of which scripts |
|---|---|---|
| Chart made again at every move | 884 ms | 469 ms |
| Chart kept | 749 ms (−15 %) | 401 ms (−14 %) |

## Columns of the chain kept when the market moves (2026-12-30)

The board gave the grid a new list of column sets at every render (67 renders out of 67 in 12 s), so AG Grid defined every column again and measured the page to fit them at each move of the market. The list is now kept, and the width of a column only grows on one chain, so a price that loses then finds a digit again does not lay the chain out twice. Same bench and conditions as above, the chart being kept in both builds.

| Build | Main thread tasks per 10 s | Of which scripts |
|---|---|---|
| Columns defined again at every move | 815 ms | 402 ms |
| Columns kept | 534 ms (−34 %) | 266 ms (−34 %) |
