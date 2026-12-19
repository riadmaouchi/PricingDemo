# Architecture and functional review — 9 December 2026

Four read-only reviews ran in parallel (technical architecture, trading functions, security and operations, desk and gateway). Nothing was executed: every point comes from reading the code, with the files that show it. "Suspected" marks what still needs a run to confirm. Points already in `docs/audit-2026-12-03.md` are not repeated unless new evidence was found. Sizes are estimates.

## 1. What to fix before anything trades

These combine into one scenario: a silo is lost, chains stop receiving market data, their requests keep a hittable price, and the desk halt may not pull them.

| # | Finding | Evidence | Fix | Size |
|---|---|---|---|---|
| A1 | **Executable quotes are renewed on stale, expired or absent market data.** The 250 ms refresh reprices with the last inputs it holds and extends the validity of an unchanged price; quoting never reads `IsSpotStale` nor `IsExpired` | `QuoteStreamGrain.cs:251-273`, `QuoteStream.cs:439-455`, `QuoteStreamMapping.cs:37-51`, `OptionPricingInputs.cs:21` | Quotability gate on the age and flags of the inputs: withdraw the quote, refuse acceptance, refuse a request on an expired chain | 1–2 d |
| A2 | **A chain is orphaned for good when its `UnderlyingGrain` is re-activated**: the follow set is in memory and the chain follows once | `UnderlyingGrain.cs:11`, `OptionChainGrain.cs:217-226`; the silo failure test starts a new watch and misses it | The chain re-asserts its follow on its timer; two-silo test killing the underlying's silo with a watch open | 0.5 d |
| A3 | **The desk halt is not a reliable kill switch**: one failed pull throws, halting again does nothing, acceptance never checks the halt | `QuoteBlotterGrain.cs:136-167`, `DeskRiskLimits.cs:44-47`, `QuoteStreamGrain.AcceptAsync` | Re-pull on every halt, catch per stream, refuse acceptance while halted | 0.5–1 d |
| A4 | **Clients hold every API scope**: a `client` user reads desk positions and can import or reconcile option chains through the gateway | `pricing-realm.json.tpl:31-32`, `GatewayAuthenticationOptions.cs:19-25`, `appsettings.json` routes `instruments` and `positions` without policy | `desk-trader` policy on positions and on every non-GET instruments route; map those scopes to the trader role in Keycloak; one test per route and role | 1 d |
| A5 | **Brokers and PostgreSQL instances are outside the network policies, NATS has no authentication**: any pod can publish a `TradeExecuted` or a newer spot tick | `network-policies.yaml:10-30`, `values.yaml:20-33`, `postgres.yaml:6-12` (suspected for the CloudNativePG labels) | NATS accounts per service, policies for NATS, Redpanda and database pods, no `natsBox` outside development | 2–3 d |
| A6 | **The option terms of a request come from the browser**: strike, right and expiry are trusted next to the option id, priced by id, booked as declared; the minimum quantity is never applied | `QuoteRequestHub.cs:24-43`, `QuoteStreamMapping.cs:29-35, 105-119`, `BookExecutedTrade.cs:24` | Resolve the terms from the chain by option id, refuse an unknown option, validate quantity against the listing | 1 d |
| A7 | **Manual prices have no collar, and a comma is always a decimal separator** (`1,250` typed on the English desk sends `1.250`) | `quoteStreams.ts:137-143`, `QuoteBlotter.tsx:46-58`, `QuoteStream.cs:229-252` | Locale-aware parsing; refuse a manual price beyond N ticks or X % from the desk fair unless confirmed; pull when fair leaves the manual bid-ask | 1.5 d |
| A8 | **A revoked user keeps working**: stale roles are kept when Keycloak refuses, sessions slide for ever, open hub connections are never re-authorized | `DeskRolesRefresh.cs:37, 69-79`, `BackendForFrontendAuthentication.cs:31-32`, `Program.cs:59-60` | Fail closed on a definitive refusal, absolute session lifetime, re-check roles in the hub filter and close connections on revocation | 2–3 d |

## 2. Trades that can be lost, stuck or wrong

| # | Finding | Evidence | Fix | Size |
|---|---|---|---|---|
| B1 | **Exhausted redelivery is undefined**: NATS abandons a trade after 10 attempts with no dead letter nor alert; Kafka blocks a partition for ever on one bad message | `NatsTransportOptions.cs:9-13`, `NatsMessageTransport.cs:73-79`, `KafkaProtocolMessageTransport.cs:113-117` | Unlimited attempts with backoff for transient failures, dead-letter topic for the rest, a counter on both, in the transport contract | 1–2 d |
| B2 | **A failed topic provisioning is cached for the life of the process** and stops a host at start-up, against the rule of the pitfalls | `TopicProvisioningCache.cs:7-10`, `MessageConsumerService.cs:17` | Evict a faulted entry, provision inside the retry loop | 0.5 d |
| B3 | **Two holes in the trade outbox of the grain**: legs can be published although the journal write failed; a grain collected with unpublished legs is never re-activated | `QuoteStreamGrain.cs:143-146, 265-268, 340, 359` | Deactivate on a failed journal write; keep the grain alive or sweep requests with unpublished legs | 1 d |
| B4 | **A strategy can fill a leg at a negative price, which Positions rejects for ever**: the whole edge lands on one leg with no floor, the documentation claims the opposite | `QuotedStrategy.cs:94-97`, `OptionPosition.cs:47-50` | Allocate pro rata floored at zero with a property test; Positions parks an unbookable trade | 1 d |
| B5 | **Acceptance waits on the broker and on the blotter after the trade is durable**: the client gets an error for a trade that will be booked (Kafka default timeout 5 min) | `QuoteStreamGrain.cs:146-150, 371-378`, `KafkaProtocolMessageTransport.cs:24` | Answer once journaled; publication and blotter notification in the background; explicit timeout | 0.5 d |
| B6 | **PostgreSQL does not know who traded**: `booked_trades` has no client, request nor quote version; the only record is the Valkey journal | `EntityFrameworkPositionBook.cs:39-47` | Three columns (expand migration) and a reconciliation of quoting trades against bookings. The request history service (in review) already archives the request | 1 d |
| B7 | **Positions never settle at expiry**, and risk exists only in the browser for the chain on screen | `OptionPosition.cs` (only `Book`), `positionMarks.ts:31-81` | Settlement use case per expiry; server-side risk per underlying; fair, vega and delta on `TradeExecuted` | 1 w |
| B8 | **Outbox**: broker sends inside one transaction, no poison handling, dispatched rows never purged | `OutboxDispatcher.cs:44-65` | Commit per message, park after N failures with a metric, purge after retention | 1 d |

## 3. Pricing and quoting quality

| # | Finding | Evidence | Fix | Size |
|---|---|---|---|---|
| C1 | **Without a smile the desk quotes at one flat 30-day DVOL with the normal one-tick spread** (about 31 ticks off on a one-day ATM option in the example); a feed outage silently moves every chain there | `OptionChainPricingSheet.cs:139-161, 253-282`, `SmileCalibration.cs:7, 25` | Indicative only (pull or widen) when the source is not the smile; fallback with a term structure | 2–3 d |
| C2 | **Risk limits are blind to notional, ratios and zero-cost packages**: 1,000 contracts on any underlying, premium tested on the net of a package | `DeskRiskLimits.cs:13-31`, `QuotedStrategy.cs:15, 104` | Limits per underlying in notional, delta and vega; gross premium; cumulative per client (with audit action 1.3) | 2–3 d |
| C3 | **Dollars, USDT and USDC are one currency** in the composite spot and the merged book; one fresh venue is enough; a timestamp in the future stays fresh (suspected) | `CompositeSpot.cs:31-56`, venue sources | Carry the quote currency and convert, two contributors minimum, deviation filter, reject future timestamps | 2–3 d |
| C4 | **Forcing volatility or carry applies to every expiry of the underlying**, against the per-expiry choice of decision 0022 | `UnderlyingPricingParameters.cs:23-35` | Hold per expiry, or replace forced volatility by an absolute mark | 2–3 d |
| C5 | **The default spread ignores the market spread, vega and the number of legs**; a four-leg package gets the two ticks of a single option | `ExecutableQuote.cs:11`, `QuoteStream.cs:404-419`, `QuotedStrategy.cs:80-81` | Half spread from the screen and vega, summed over legs, per client tier | 3–4 d |
| C6 | **Parity discount factor bounds do not scale with time**: a one-day expiry can show a 60 % rate; forward sound, rho and theta meaningless | `MarketCarry.cs:15-17, 76-81` | Fix the discount factor from the rate and regress the forward only | 0.5 d |
| C7 (done) | **Prices assumed in cents, forwards in hundreds**: DOGE strikes 0.175 and 0.18 both read 0.18, sub-cent moves do not travel, the grid rounds the forward to 100 | `deskLanguage.ts:93, 102`, `TraderBoardMeasures.cs:9`, `ChainGrid.tsx:298` | Decimals and tolerance from the tick size; forward relative to the strike spacing | 2 d |
| C8 | **The dollar grid of an inverse listing moves with every spot tick**, so versions change and hits are refused as stale (effect suspected) | `PremiumTickSchedule.cs:26` | Fixed dollar grid per underlying, or quote in coin | 1–2 d |

## 4. Resilience and scale

| # | Finding | Evidence | Fix | Size |
|---|---|---|---|---|
| D1 | **One unreplicated, unauthenticated Valkey holds five things**: membership, request journals, desk state, the session key ring, feed claims; no backup | `orleans.yaml:40, 58-59`, `SharedSessionKeys.cs:16-23` | Separate membership and claims from durable state; ACL per consumer; encrypt the key ring; replication and snapshots | 3–4 d |
| D2 | **Market data ingestion is one sequential loop per topic per silo**: a call to a dying silo stalls every tick of every underlying | `MessageConsumerService.cs:38-41`, tick handlers, `IUnderlyingGrain.cs:8-15` | One-way tick calls or bounded parallelism per underlying; lag metric and benchmark | 1 d |
| D3 | **The chain stream of the desk never comes back once the hub closed** (reconnection gives up after about 18 s; a restart raises no resubscription) | `optionChainHub.ts:21`, `useOptionChainStream.ts:54-65`, `sharedHubConnection.ts:53-65` | One "connection available again" event; resubscribe on error as the quote client does | 1 d |
| D4 | **A frozen board looks live**: no heartbeat from the gateway, freshness read from the last message only | `OptionChainFeeds.cs:98-124`, `OptionChainBoard.tsx:162-166` | Desk-side staleness on the valuation age and the connection; liveness message per stream | 1 d |
| D5 | **Each request costs a whole chain per update and a Valkey write per price**; the blotter re-emits every view to every trader | `QuoteStreamGrain.cs:217-232, 343-372`, `QuoteBlotterGrain.cs:110-125` | Stream only the requested options, reserve versions in blocks, blotter deltas; with benchmarks | 2–3 d |
| D6 | **Backups and recovery**: the Keycloak database is not backed up, client secrets cannot be rotated, no restore runbook | `database-backups.yaml:5`, `keycloak.yaml:2-28`, `cluster-generated-secrets.yaml:29` | Back up Keycloak, reconcile both secrets, rehearse a restore, alert on backup age | 3 d |
| D7 | **Alerts go nowhere and the money path has no metric**: no receiver, no meter in Quoting, Positions nor Messaging | `kube-prometheus-stack.yaml:17-18`, `ServiceDefaultsExtensions.cs:62` | Meters, rules (unpublished legs, handler failures, backups), a receiver per environment | 3 d |
| D8 | **Strict mesh mTLS is declared for a namespace whose callers are outside the mesh** (never deployed, suspected) | `cluster-baseline/templates/baseline.yaml:9-11, 46-53` | Enrol the ingress and operators, authorization policies; measured on the workstation first (issue #43) | 2–3 d |
| D9 | **Hubs accept WebSockets from any origin**; Grafana and Keycloak are same-site siblings | no `Origin` check in `src/Gateway`, `gateway-api.yaml:25-27` | Reject foreign origins on hub upgrade | 0.5 d |
| D10 | **Kafka path for market data replays history after an outage** and produces one awaited message at a time (suspected, to measure before Azure) | `KafkaProtocolMessageTransport.cs:24, 44-47, 93-97` | Seek to the end for latest-value topics; produce a round without awaiting each report | 1 d |

## 5. Smaller points

- Browser clock against a two-second validity decides whether a client can hit (`quoteStreams.ts:122-131`): send the server time.
- Each favourite opens a full chain stream to read one spot (`useFavouriteSpots.ts:52-66`): a spot stream.
- Spread and skew steppers lose quick clicks and two traders overwrite each other (`QuoteBlotter.tsx:280-283`).
- The chain cannot be operated from the keyboard (`ChainGrid.tsx:387`); the trader is not told a request arrived; no trade history, filters nor export.
- Trading rules live only in the browser (fees, edge, signals, position marks) and the glossary disagrees with the code on fee caps.
- An unknown chain makes a request spin without delay (`QuoteStreamGrain.cs:213-245`); option-chain hub methods take any user and any key.
- `OptionChainRevised` is ignored unless contracts were added, so a tick size change does not reach a watched chain.
- The reconciliation job cannot reach flagd; no egress policy; `/realms` exposed whole; Grafana public with a local password.
- Refresh-token rotation with three uncoordinated refreshers (suspected sign-outs).
- Documentation and code disagree on five points (futures carry floor, staleness setting not wired, fee caps, leg floor, decision history limit); `docs/pitfalls.md` still says clients receive the trader message, which `ToClientMessage` fixed.
- Missing before real trading: a hedging path, client tiers, fees and settlement currency on trades.

## 6. Keep

- Conflation by construction end to end; a slow trader or silo never builds a queue.
- Deterministic A/B arbitration on venue timestamps, no leader election.
- One transport contract run against real brokers; idempotent booking by trade id.
- Failures translated at boundaries; one long-lived load-balanced gRPC channel.
- Generated wire contract that breaks `tsc`; exact executable amounts as strings; last look with the price seen.
- Carry hierarchy, smile valued from neighbours, crossed markets shown as they are.
- BFF session cookie, request ownership checks, no secret rendered, hardened containers.

## 7. Suggested order

1. **A1, A2, A3** together (about 3 days): the path from one silo loss to hittable prices on dead market data.
2. **A4, A6, A7** (about 3.5 days): what a client or a typing mistake can do today.
3. **B1 to B5** (about 5 days): trades lost, stuck or wrong.
4. **A5, A8, D1, D9** (about 9 days): security of the cluster and of sessions.
5. **C1, C2, C6** then the rest of sections 3 and 4, with the Azure target.
