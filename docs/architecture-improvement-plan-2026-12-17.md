# Architecture improvement plan (17 December 2026)

Where the architecture stands after the review of 9 December ([architecture-review-2026-12-09.md](architecture-review-2026-12-09.md)) and the client site split ([decision 0030](decisions/0030-client-site-and-trader-cockpit.md)), and what to improve next. The safety findings of the review (sections 1 and 2, A1 to A8 and B1 to B5) are fixed and recorded in [pitfalls.md](pitfalls.md). This plan covers what remains and what the work since then revealed.

Each item says what is wrong today, what to do, how it is proven, and what it costs. Items marked **measure first** change nothing until a number justifies them.

## 1. Money path: nothing lost, everything attributable

| # | Today | Improvement | Proof | Effort |
|---|---|---|---|---|
| M1 (done: `QuoteStreamGrain` registers the `unpublished-trade-legs` reminder before journaling a trade and removes it once every leg is published) | A silo crash leaves the unpublished legs of a trade in the journal until something activates the request again (grain timers do not survive a crash) | An Orleans reminder per request with unpublished legs, registered before the trade is journaled and removed once every leg is published; reminders stored in `desk-state` | Grain test: kill the silo between journal and publication, the legs are published without any call to the request | 2 d |
| M2 (done in #197: `TradeExecuted` carries the request, client and quote version, kept on `booked_trades`) | PostgreSQL does not know who traded: `booked_trades` has no client, request nor quote version (review B6); the only link is the request archive | `TradeExecuted` carries client, request id and quote version (additive contract change); Positions stores them; RequestHistory and Positions join on the trade id | Integration test: a booked trade is traced back to its request and client from PostgreSQL alone | 2 d |
| M3 (done: decision 0035) | Positions never settle at expiry (review B7): an expired option stays open for ever | A daily settlement use case closes expired positions at intrinsic value from the composite spot at expiry, as a `PositionSettled` booking, idempotent by option and expiry | Unit and integration tests; time-travel test over an expiry | 3 d |
| M4 (kept as decided by 0029 on 19 December 2026: stay on the alpha, the watches flag a stable release, the grain storage snapshot is the fallback on a trigger; no PostgreSQL event store) | Request journals live on alpha Orleans Journaling over Valkey | Follow the exit plan of [decision 0029](decisions/0029-exit-plan-from-alpha-orleans-journaling.md): event-sourced request state in PostgreSQL behind the same grain | Journal contract tests on both stores; migration of open requests | 5 d |

## 2. Isolation between pricing and quoting

Quoting grains run in the pricing silo (`Pricing.Silo` calls `AddQuotingGrainServices`). A request follows its chain with a grain-to-grain call, and Orleans already spreads requests over every silo pod. The cost: revaluation bursts and quote refreshes share CPU, scale together and restart together. This choice was never recorded.

| # | Improvement | Proof | Effort |
|---|---|---|---|
| I1 (done: decision 0034) | Record the shared silo in an ADR, with the exit: a `Quoting.Silo` host in the same cluster and a placement rule that keeps quoting grains on its pods | ADR | 0.5 d |
| I2 (done: `RefreshDelayUnderLoadTests`, refresh delay p95 8 to 10 ms against a 25 ms budget during a revaluation storm, `benchmarks.md`) | **Measure first**: load test with many open requests during a revaluation storm; metric `quoting.refresh_delay` (time between a chain update and the quote it produces) next to the revaluation time | Recorded in `benchmarks.md` with a budget | 1.5 d |
| I3 (not needed: I2 shows no contention, decision 0034 stands) | Only if I2 shows contention: dedicated quoting silo with silo roles and placement | Same load test, before and after | 4 d |
| I4 (done: `LatestValuePerKey`, per underlying and venue) | Market data ingestion is one sequential loop per topic per silo (review D2): a slow grain call stalls every underlying | Partition the consumer by underlying (a bounded channel per key, latest value only) so one slow underlying never delays another | Coyote scenario; test with one stalled underlying | 3 d |
| I5 (done: a request watches only its legs, the blotter sends each trader only what changed) | Each request costs a whole chain update per refresh and the blotter re-emits every view to every trader (review D5) | A per-option watch on the chain grain (one value, not the columnar chain) and blotter deltas per trader | Allocation benchmark; load test | 4 d |

## 3. Front doors and the edge

| # | Today | Improvement | Proof | Effort |
|---|---|---|---|---|
| E1 (done under Aspire: `gateway-client` in the Client audience and the client site on https://localhost:5174) | The client site has its own gateway and host only in staging and production; Aspire and the workstation serve it as a page of the cockpit host, with the cockpit session | A `clientSite` switch on the workstation (off by default for memory) and a second gateway under Aspire with the Client audience, so the separation is tested where it is developed | e2e on the client host: a trader session does not apply, cockpit routes answer 404 | 1.5 d |
| E2 (done on the desk: the valuation time is aged against the desk clock, a minute without valuation reads frozen; venues republish unchanged chains every 30 s, so a quiet market is never frozen and no new wire message was needed) | A frozen board looks live: the gateway sends no heartbeat and freshness is read from the last message (review D4) | A heartbeat per chain stream carrying the engine time; the board shows "stale" after two missed beats | Desk test with a frozen clock; e2e cutting the upstream | 1.5 d |
| E3 (done: shared buckets in Valkey, local limits as the fallback) | Rate limits are per gateway pod, a deliberate approximation | Token buckets in Valkey (one Lua script, `KEYS`/`ARGV`), local fallback when Valkey is away | Two-gateway integration test | 2 d |
| E4 (started: header popovers and notices loaded on first use, cockpit 190.1 → 160.6 KB, signed-in client 179.5 → 158.3 KB with a budget of its own, client sign-in 107.3 KB (#462); pickers, markets view and toaster loaded on demand, client 205.2 → 160.8 KB with the expired expiries menu on demand, cockpit 233.1 → 225.3 KB; workspaces to come) | One React application with two pages; the client site starts with 217 KB of JavaScript against a 120 KB target | npm workspaces: `desk-kit` (shell, wire, formatters), `apps/client`, `apps/cockpit`; the client drops the notifications and select libraries it barely uses | Bundle budget lowered step by step | 5 d |
| E5 (done: proven on the workstation cluster) | The JetStream API is open to every messaging client | Per-client JetStream permissions (streams and consumers of its own topics) | Messaging contract: a client cannot read another's stream | 1.5 d |

## 4. Data and market inputs

| # | Today | Improvement | Proof | Effort |
|---|---|---|---|---|
| D1 (done for tether: USDT/USD from Kraken and Coinbase, conversion and depeg in the composite spot) | Dollars, USDT and USDC are one currency in the composite spot (review C3) | A quote currency per venue pair and a stablecoin basis (from venues quoting both), applied before the median; a depeg beyond a bound sets the venue aside | Property tests; replay of a depeg day | 3 d |
| D2 (done: holds per expiry in the engine and in the desk parameters view) | A forced volatility or carry applies to every expiry of the underlying (review C4), against the per-expiry marks of decision 0022 | Holds per underlying and expiry, the underlying-wide hold kept as a shortcut | Use case and API tests; migration expand/contract | 3 d |
| D3 | Every feed is public and unlicensed for redistribution ([feed licences](feed-licences-2026-12-17.md)); venue adapters are the only source | A licensed aggregator behind the same `MarketData` ports, chosen per venue by configuration; the client switch `ClientSite:ShowsVenueQuotes` follows the licence | Same contract tests as the venue adapters | 4 d after the owner signs |
| D4 (done: decision 0036, the topic stays without a consumer) | `instruments.option-chain-listed` has no consumer | Either a consumer (pre-warm the chain grain on listing) or remove the topic | Decision in an ADR | 0.5 d |

## 5. Operability

| # | Today | Improvement | Proof | Effort |
|---|---|---|---|---|
| O1 (started: objectives tick to desk, request to quote and hit to booking with burn-rate alerts unit-tested by promtool, booking delay measured, latency buckets in seconds; receiver and audit export to come) | Alerts have no receiver and the money path few business metrics (review D7); issue #28 | Service objectives per flow (tick to desk, request to quote, hit to booking) with burn-rate alerts, a receiver, and an audit export of decisions | Rules unit-tested with `promtool`; a fault injected in staging pages | 4 d |
| O2 | Staging and production render but run nowhere; issues #26, #27 | The Azure target of [decision 0032](decisions/0032-azure-target-aks-declared-like-the-workstation.md): Cluster API and Azure Service Operator manifests, feeders on premises | First apply in a subscription | Needs the subscription |
| O3 (done: a red `main` opens the issue "main is red" from the `checks` job within minutes and the next green run closes it, `redMainRequests`) | Two green pull requests broke `main` together on 17 December (a test and a signature met at merge) | Required checks on a branch up to date with `main`, or a post-merge build of `main` that opens an issue at once; the merge queue is not offered on a personal repository | The pitfall cannot recur without a red signal within minutes | 0.5 d |
| O4 (started: end-to-end scenarios on a simulated spot that is a function of time, identical on every replica and run, and on the first expiry at least three days ahead (decision 0049, #464); floors raised by tests that kill survivors, Gateway 68 → 74, Quoting.Grains 54 → 65, Pricing.Grains 37 → 56 (#461, #465, #470); Stryker's Microsoft Testing Platform runner misses kills made through the grain test cluster and static initialisers, so grain floors wait for a measured run on another runner) | Mutation floors of the gateway (49), `Quoting.Grains` (49) and `Pricing.Grains` (35) are far from 80; end-to-end tests share a live market (audit I14) | Kill the survivors from the kept reports; a replayed market source for end-to-end tests with one test underlying per scenario | Floors raised to 80; end-to-end runs identical twice | 8 d |
| O5 (done: grains read a keyed market clock, the test silos set it to `TestClock`, `time-travel` runs the grain tests) | Grain tests cannot travel in time: `TestCluster` silos read the real clock | A `TimeProvider` registered in the test silos and read by every grain timer | Time-travel group includes the grain tests | 2 d |

## 6. Suggested order

1. **M1, M2, O3** (5 days): no trade without its legs, every trade attributable, `main` never silently red.
2. **I1, I2, E2** (3.5 days): record and measure the shared silo; a frozen board says so.
3. **O4** in the background, project by project, since each step only adds tests.
4. **M3, D2, D1** (9 days): positions that settle, holds per expiry, a sound composite spot.
5. **E1, E3, E5, I4** (8 days): separation tested locally, limits and broker permissions tightened, ingestion that one underlying cannot stall.
6. **I5, E4, M4**: the larger refactorings, each behind its measurement.
7. **O1, O2, D3** when the owner provides the Azure subscription and the data licence.

## 7. Keep

What the review listed as sound stays as it is: clean architecture enforced by tests, every replica active, conflation at every stage, the messaging abstraction with one contract suite, the BFF without tokens in the browser, decisions and pitfalls written down. No item of this plan changes a boundary between contexts.
