# MINT (PricingDemo)

MINT is an option pricing and trading platform (name, logo, colours: `branding/brand-guidelines.md`, decision 0073) built as resilient microservices on .NET 11, Orleans 10, Aspire 17, React 19, Kubernetes (Helm) and Dagger CI.

## Non-negotiable rules

- **No comments in code.** Names of types, methods and variables must make intent explicit. Generated code (EF migrations) is stripped by `eng/addMigrationCommand.ts`.
- **No attribution.** Never add `Co-Authored-By` or "Generated with Claude Code" lines to commits or pull requests.
- **Conventional Commits titles.** A pull request title is `type(scope): description`, lower case, no full stop: `feat` (minor), `fix`/`perf`/`deps`/`revert` (patch), `!` for a breaking contract change, `build`/`ci`/`test`/`docs`/`refactor`/`style`/`chore` release nothing; scopes are the contexts and shipped parts (`ci/plan/pullRequestTitle.ts`). Releases come from the release pull request of release-please, merged by the maintainer only (decision 0025).
- **Business vocabulary first.** Name things the way an option trader would (see glossary). Technical words are only acceptable inside technical adapters (messaging, persistence, hosting).
- **No catch-all names.** No project, namespace or type named `Core`, `Domain`, `Common`, `Shared`, `Helpers`, `Utils`, `Manager`. Enforced by `tests/Architecture.Tests`.
- **Performance claims need a benchmark.** Any optimization ships with a BenchmarkDotNet benchmark (`[MemoryDiagnoser]`) and before/after numbers recorded in `docs/benchmarks.md`. Never claim a gain without measuring it.
- **Tests must be proven.** Run Stryker.NET on the projects you change; the mutation score must not decrease (CI breaks below 80).
- **Concurrent code needs Coyote.** Any shared mutable state outside an Orleans grain (feeds, caches, conflation boards) gets a systematic concurrency scenario in `tests/Concurrency.Scenarios`, run by `tests/Concurrency.Tests`. Coyote 1.7 controls `Monitor` but not `System.Threading.Lock` nor `ConfigureAwait(ConfigureAwaitOptions)`: use `lock (object)` and try/catch in Coyote-tested types.
- **Time comes from a provider.** Services read time, wait and time out through the injected `TimeProvider` (banned otherwise by `src/BannedSymbols.txt`, RS0030); the desk reads time through `useDeskClock()` only.
- **No warning left behind.** Biome fails on warnings, knip on unused desk code, and InspectCode (the engine of Rider) on any rule above `eng/code-inspection-baseline.json`; lower the baseline when you fix findings.
- **Every check runs in Dagger.** A new kind of check becomes a function in its file of `ci/src/checks`, exposed by `ci/src/index.ts`, added to `checks` and to `checkFilesByGroup` (`ci/plan/pipelineChecks.ts`), so that only the changes it concerns run it.
- **Tooling is typed and tested.** No shell or Python script: pipeline logic is a Dagger function in `ci/src` (pure logic in its own file, tested by `ciModuleTests`); workstation and platform tools are TypeScript in `eng/` (pure logic in `eng/<tool>.ts`, the command line in `eng/<tool>Command.ts`, tests in `eng/test` run by `engToolTests`, dependencies in `eng/package.json`), run with the Node that mise pins; a task in `mise.toml` calls a tool directly. The one exception is `eng/workstation-tooling.sh`, which installs mise and therefore runs before any Node exists.
- **Previews are allowed** when the stable package lags behind .NET 11.
- **Stateless, every replica active.** Every service runs several interchangeable pods at once: shared state lives in an external store, duplicates are removed deterministically downstream (A/B arbitration on venue timestamps, versions, sequences). No leader election, no active/standby, no sticky sessions; if active-active is impossible for a component, ask before choosing another pattern. Multi-instance behaviour is proven by tests.

## Architecture

Clean architecture per bounded context. Dependencies point inwards only; `tests/Architecture.Tests` fails the build otherwise.

```
<Context>.Entities    business rules, no dependency at all
<Context>.UseCases    application rules and ports (interfaces), depends on Entities only
<Context>.Adapters    implementations of ports: EF Core, messaging, gRPC, HTTP, external venues
<Context>.Contracts   published language: integration events, topics, gRPC protos, Orleans grain interfaces
<Context>.Api|Silo|Feeder   composition root (host)
```

A context reaches another context only through its `Contracts`.

| Context | Host | Responsibility |
|---|---|---|
| Instruments | `Instruments.Api` | Listed option chains; import from Deribit, OKX, Bybit, Binance |
| PricingParameters | `PricingParameters.Api` | Versioned volatility, rates, dividends; calibration from Deribit DVOL and FRED; daily price and volatility index of the last 1,000 days read from Deribit (gRPC `ListDailyMarkets`, bitcoin and ether) |
| MarketData | `MarketData.Feeder` | Venue spot ticks (WebSocket, venue timestamps) and option chain quotes (WebSocket tickers of Deribit, Binance, Bybit and OKX, per-option venue timestamps), conflated and published when they change; every replica is active (A/B feeds) |
| Pricing | `Pricing.Silo` | Orleans grains: `UnderlyingGrain` arbitrates the A/B venue feeds and computes the composite spot, `OptionChainGrain` revalues a whole chain and streams theoretical values |
| Quoting | `Pricing.Silo` (hosted; on silos of its own with `Silo:Role`, decision 0099) | Requests for stream: `QuoteStreamGrain` streams executable two-way prices from the theoretical value, last-look acceptance, durable `TradeExecuted`; `QuoteBlotterGrain` for the trader |
| Backtests of quoting | `Quoting.Backtester` | Replays of the desk rules on the recorded market, away from the silo that quotes: one hedge under one to four settings over a recorded period of at most a day (`CompareHedges`, `POST /v1/hedge-comparisons`, scope `backtests.run`, decision 0059) |
| Positions | `Positions.Api` | Desk positions booked from `TradeExecuted` (durable, competing, idempotent by trade id), PostgreSQL schema `positions`, REST `positions.read` |
| TokenLedger | `TokenLedger.Api` | Accounts of the simulated dollar token of the desk: deposits, issuances, transfers and redemptions, each recorded once by its identifier, and the audit of the reserve; settles each `TradeExecuted`, the option delivered only against its premium, and pays the result of expired options at the delivery price read from Positions over gRPC; copied on a test blockchain when `TokenNetwork:Address` is set, PostgreSQL staying the ledger (`ITokenNetwork`, `DeskToken.sol`, compiled by `node eng/compileTokenContractCommand.ts`, decision 0100); PostgreSQL schema `token_ledger`, REST `token-ledger.read` and `token-ledger.move`, both for traders only (decision 0082) |
| MarketHistory | `MarketHistory.Recorder` | Every venue spot tick, every traded second of a venue (the larger volume of the two feeders kept) and one sample per option, venue and second, recorded as published (competing, duplicates of A/B feeders kept once) into TimescaleDB hypertables, schema `market_history`; gRPC readings `market-history.read` (ticks and traded seconds of a period, option quotes of one chain, mid of each option of a chain at an instant, time-weighted price, volume profile), at most a month per reading, which the hedge order reads for its benchmark when `InternalServices:MarketHistoryGrpc` is set, keeping its own samples otherwise (decision 0053) |
| Gateway | `Gateway` | BFF: OIDC cookie session, YARP to APIs with the user token, SignalR snapshot/delta streams |
| TraderAgent | `TraderAgent.Api` | Read-only assistant of one trader over Claude on Microsoft Foundry (decision 0033): the question, its limits, its readings, the answer streamed as server-sent events; off by default (`components.traderAgent`) |
| Desk UI | `web` | React desk showing option chains |
| Desktop cockpit | `desktop` | Tauri 2 shell around the web cockpit (decision 0056): the desk host it may load, where navigation goes, the commands the page may reach (`shell-rules`); the Tauri application wires them (`app`, `settings.json` in the settings folder of the application, `PRICING_DESK_HOST` and `PRICING_SIGN_IN_HOST` before it) |
| MarketNews | `MarketNews.Api` | Economic calendar of the desk: central bank decisions, inflation, employment, growth and consumer spending, read from free official sources, and announcements of Deribit, OKX and Bybit (decision 0058); every replica reads the sources, PostgreSQL schema `market_news`, REST `market-news.read` |

### Communication

- **State propagation**: messaging abstraction (`Messaging`), outbox for events born in a database transaction.
- **Hot path**: Orleans calls and `IAsyncEnumerable` streaming grain calls.
- **Synchronous internal reads**: gRPC (`Protos/` in Contracts, linted by buf), client-side round robin in Kubernetes (`dns:///` addresses).
- **External and UI**: REST with OpenAPI 3.1 documents generated at build into `api/`, linted by Spectral (`api/.spectral.yaml`).
- **Desk wire types**: `web/packages/desk-kit/src/wire/deskWire.generated.ts` is generated from the gateway hubs and their messages by `tests/Gateway.Tests/DeskWire` (`UPDATE_DESK_WIRE=1 dotnet test tests/Gateway.Tests -- --filter-class "*DeskWireTypesTests"`); the test fails when the file is stale and checks the names against what the MessagePack hub protocol really sends. Desk types only narrow wire strings (`Refined`), hub calls go through typed helpers (`invokeOnOptionChainHub`, `streamFromOptionChainHub`, the quote request client), so a renamed method, argument or field breaks `tsc`.
- **Trader stream**: named measures (`TraderBoardMeasures`: theoretical value, greeks with rho, bid, ask, implied volatilities); the snapshot carries the measure names, so adding a measure never breaks the desk; snapshot then deltas per trader, computed against what that trader was last sent with display-precision tolerance; periodic snapshot refresh; sequence/base-sequence gap detection in the UI.

### Messaging transports

Selected with `Messaging:Transport` (`Nats`, `Redpanda`, `Dapr`, `EventHubs`, `RabbitMq`); application code only knows `Messaging`. Redpanda and Event Hubs share `Messaging.KafkaProtocol`. Every transport must pass `tests/Messaging.ContractTests/MessageTransportContract.cs`.

| Mode | NATS | Redpanda | Dapr | Event Hubs (Kafka endpoint) | RabbitMQ |
|---|---|---|---|---|---|
| `LatestValueOnly` | Core pub/sub, queue group when competing | Compacted topic | Component semantics | Event hub with short retention (compaction only on Premium/Dedicated) | Fanout exchange; own queue, or one queue per group, whose prices expire after 5 seconds |
| `Durable` + `Competing` | JetStream durable pull consumer | Consumer group, offset stored on ack and committed every second | Component `messaging`, `consumerGroup={appID}` | As Redpanda | Quorum queue per group, first filled from the history of the topic |
| `Durable` + `Broadcast` | JetStream ordered consumer | One group per instance | Component `messaging-broadcast`, `consumerGroup={uuid}` | As Redpanda (Kafka groups are created on demand) | Exclusive queue per instance |

Event hubs are infrastructure (Bicep, emulator configuration): services never create them, and a namespace tier limits their number (Standard 10, emulator 10).

Handlers must be idempotent (at-least-once delivery): compare versions or sequences, never assume exactly-once.

## Decisions

Structuring decisions are recorded in `docs/decisions/` (one short ADR each: context, decision, consequences). Read them before revisiting one; add one when a choice is made with the user.

## Glossary

| Term | Meaning in code |
|---|---|
| Option chain | All listed options of one underlying for one expiry date (`OptionChainKey`) |
| Listed option | One contract of a chain: right (call/put) and strike (`ListedOption`) |
| Option product | What sets the expiry time of the options of an underlying: a local time in a time zone, 08:00 UTC for crypto options, 16:00 in New York for the S&P 500; published by Instruments, read by pricing, quoting and positions through `IOptionExpirySchedule` and by the desk from `optionProducts.generated.ts`, regenerated with `UPDATE_DESK_WIRE=1` as the wire types are (`OptionProduct`, `OptionProducts`, `expiresAt`, decision 0060) |
| Trading calendar | When the exchange of a product is open: session, holidays, short days closing at 13:00 in New York; crypto products have none and never close (`ITradingCalendar`, `NewYorkStockExchangeCalendar`, `OptionProduct.IsOpenAt`, decision 0060); the desk says when a closed market opens (`MarketHours`, `tradingSessions.generated.ts`) |
| Contract multiplier | Units of the underlying in one contract, 100 for an S&P 500 option and 1 for crypto; it belongs to the product, prices stay per unit and quantities in contracts, and the premium, notional, vega, exposure and hedge of a request count it, as do the results of positions and the amounts on the desk (`OptionProduct.ContractMultiplier`, `IContractMultipliers`, desk `unitsOf`, decision 0060) |
| Expiry slice | Discount factors and time scaling shared by every option of an expiry (`ExpirySlice`) |
| Underlying market | Spot, volatility, rate and dividend yield used to value (`UnderlyingMarket`) |
| Theoretical value | Model price of an option, with its greeks (`OptionValuation`) |
| Desk marks | The trader's volatility view per underlying and expiry, relative to the market smile: ATM shift and skew shift in volatility points (`DeskVolatilityMarks`, decision 0022); a change beyond 2 points needs a reason, beyond 10 points is made in steps, and marks go back to the market after 24 hours (`DeskMarksPolicy`) |
| Desk fair price | Value of an option at the desk volatility (market smile shifted by the desk marks); requests for stream are quoted around it, edge is measured against it, clients never see it |
| Pricing sheet | Revaluation state of one chain: latest spot, parameters, valuations (`OptionChainPricingSheet`) |
| Revalue | Recompute the theoretical values of a chain |
| Chain replay | A recorded market played back through the live pricing code (composite spot, venue quotes, pricing sheet) at the live revaluation rate, on the recorded time only, so a day gives the same values each time; an option sample is known once its second is over (`OptionChainReplay`, decision 0057); a period of at most an hour is read from the market history with the chain as it was listed then, and given to the backtests through `IRecordedChainReplay` (`ReplayRecordedChain`, decision 0064) |
| Spot quote | Price of the underlying at an instant (`SpotQuote`) |
| Stale spot | Spot older than the staleness threshold; values are flagged, never hidden |
| Spot history | The composite spot of an underlying sampled every 15 minutes over the last 24 hours by `UnderlyingGrain`, kept in `desk-state` so a reactivation keeps it; the change over 24 hours is measured against the sample of the same quarter of an hour the day before (`SpotHistory`) |
| Stablecoin peg | Price of a stablecoin against the currency it stands for (USDC and USDT against the dollar, EURC against the euro, the dollar price of the token divided by that of the euro): held, strained beyond 0.25 %, lost beyond 0.5 % (the threshold that sets the venues quoting in tether aside), unknown without a quote of the last 5 minutes; shown in the risk strip, a trader is warned when it gets worse (`StablecoinPeg`, `StablecoinPegsGrain`, decision 0081) |
| Composite spot | Median of the fresh venue quotes of an underlying that agree within 2 % of each other, at least two once two venues are known, computed by `UnderlyingGrain` (`CompositeSpot`); venues quoting in tether are converted to dollars at the tether basis first, and set aside when tether is more than 0.5 % off the dollar (`StablecoinBasis`) |
| A/B feeds | Several active feeders publish the same venue ticks; the engine keeps the newest tick per venue (or per option venue symbol) by venue timestamp and drops duplicates (`CompositeSpot`, `VenueChainQuotes`) |
| Venue | Exchange providing quotes or listings (Deribit, Binance, OKX, Bybit, Coinbase, Kraken, Bitstamp; Alpaca for index options once its key is given, decision 0061); a venue follows only the underlyings it trades (`UnderlyingsTradedOnVenue`) |
| Parity-implied level | Level of an index read from its options when no source gives it: median of strike + call mid − put mid over the strikes nearest the money (`ParityImpliedLevel`) |
| Calibration | Setting pricing parameters from market sources |
| Forced parameter | A trader forces the desk volatility (no smile) or carry (no put-call parity) over what the market implies; calibration never overwrites it; every change is a revision with its author (`PricingParametersHold`, `PricingParametersRevision`, decision 0019); a hold can also be set for one expiry only, the chains of that expiry being valued with it (`ExpiryPricingHold`, `HoldExpiryPricingParameters`); a trader change beyond 5 volatility points or 1 rate point needs a reason kept on the revision, one beyond 25 or 10 points is made in steps (`PricingParametersChangePolicy`) |
| Pricing inputs | What a chain was really valued with: volatility source (smile, parameters, forced), carry source (put-call parity, parameters, forced), rate, dividend, discount factor, forward (`ChainPricingInputs`) |
| Trader board | What one trader currently sees for a chain; fed by snapshot and delta messages |
| Venue listing | How a venue trades a contract: venue symbol, premium currency, contract multiplier, minimum quantity, tick sizes (`VenueListing`) |
| Tick size schedule | Tick sizes by price step; bids round down, asks round up (`TickSizeSchedule`); the tick of an option quoted in its underlying is converted to dollars at a spot rounded to half a unit of its second digit, so a price moves only when the option is worth another tick (`PremiumTickSchedule.ConversionSpotOf`, decision 0094) |
| Reconciliation | Aligning listed chains with what venues offer now: list, revise, delist, never on a venue outage (`ReconcileOptionChains`) |
| Delisting | A venue stops trading a contract; the listing is kept with `DelistedAt`, never deleted |
| Market quote | Best bid and ask of a listed option across venues, in dollars, with the venue mark volatility (`OptionMarketQuote`) |
| Implied volatility | Volatility that makes Black-Scholes reproduce a market premium, solved per option on bid, mid and ask (`ImpliedVolatility`) |
| Model volatility | Volatility the theoretical value of a strike is computed with: the smile when the market quotes enough strikes, otherwise the calibrated volatility |
| Request for stream (RFS) | A client asks for a continuously refreshed executable price on one listed option and quantity (`QuoteStream`) |
| Executable quote | Bid and ask the client can hit, with a version and a validity (`ExecutableQuote`) |
| Client tier | A name the desk gives a group of clients (Gold, Silver…); an automatic pricing rule can be for one tier only and then comes before the rules for every client; the trader places a client in a tier from its client card (`ClientTiers`, `AutoPricingRule.ClientTier`) |
| Half spread / skew | Automatic pricing around the theoretical value rounded to the nearest tick, in ticks of the option; a package takes the half spread once per contract of its legs (ratios summed) (`AutomaticPricing`) |
| Event widening | Ticks an automatic pricing rule adds to its half spread from 10 minutes before a scheduled economic event until 10 minutes after; chosen by the trader, 0 by default (`AutoPricingRule.EventWideningInTicks`, `EconomicEventWindow`, decision 0058) |
| Inventory lean | An automatic pricing rule with a maximum inventory skew moves its skew by up to that many ticks against the desk dollar delta of the underlying relative to its limit, against the sign of the option delta (a desk long delta cheapens calls, dearer puts), and with a maximum vega skew by up to that many ticks against the net desk vega relative to its limit (a desk long vega cheapens the options it sells), both within the largest skew of 50 ticks and keeping the minimum edge; 0 by default, a manual skew replaces it (`InventoryLean`, `DeskInventory`, decision 0039) |
| Volatility shift | A trader moves the volatility of one request for stream by a few points; each leg is revalued by the engine at its desk volatility plus the shift (vega × shift only while the engine cannot answer); recorded as a decision, the desk parameters untouched (`QuoteStream.ShiftVolatility`, `IOptionChainGrain.ValueWithVolatilityShiftAsync`, decisions 0020 and 0028) |
| Pricing trace | What an executable quote was priced with, leg by leg: theoretical value, model volatility, vega, forward, spot, parameters version and sources, and the screen bid and ask it was priced against; kept on the trade, whose price is then told against the screen mid (`LegPricingTrace`, `ScreenMidAtTrade`) |
| Size adjustment | One tick per doubling of the requested quantity beyond the size shown on the screen, per side (`SizeAdjustment`); a covered size is never quoted wider than the screen (`ScreenMarket`) |
| Client parent order | A client asks for a quantity of one listed option over a duration, within a limit price; the desk works it as one request for stream at a time, sized on a time-weighted schedule and rounded down to the step of the request, books each child trade exactly once (also one the client took by hand beyond the limit, which only bounds what the order hits itself; never one taken the other way), and the client follows the quantity done and the average price; the trader pauses, resumes or stops it, and what is not done one minute after the deadline (the closing window of the hedge order, so the last step can still trade) expires; a client starts one, follows its own and may stop it, never pause it, through the gateway (`StartParentOrder`, `DescribeParentOrders`, `StopOwnParentOrder`), the desk keeps the latest 200 with their client, and a trader reads every one with what it allows now and pauses, resumes or stops it (`ClientParentOrder.AllowedActions`, `DescribeDeskParentOrders`); the client site offers it below the ticket, in steps of the precision of the quantity, and lists the client's own orders under the chain (`ParentOrderTicket`, `ClientParentOrders`), the cockpit lists every client's above the requests (`DeskParentOrders`) (`ClientParentOrder`, plan item A2) |
| Client API | A client program asks for a price on one listed option under an identifier it chooses (the same request sent again opens nothing more), follows it as server-sent events and trades the price it saw, under `/v1` of the client gateway when `ClientSite:OffersApi` is on (`ClientApi`, `api/client-api.json`, decision 0077) |
| Partial fill | A hit refused for a risk limit offers the largest part of the request every limit allows, rounded down to the precision of the request; the client trades it in one click at the price shown, never automatically; from then on the request is shown and archived at the quantity traded, the quantity asked staying in its first decision (`QuantityTradedOrRequested`, `AcceptableShareOf`, `QuoteStream.PartOf`, `AcceptPart`, decision 0041) |
| Pull | The trader withdraws the price; the client cannot trade until it is resumed |
| Handling of a request | The trader who says they work on an open request: taken on, handed over to a colleague present in the last minute, or released, each kept in the decision history; it tells the colleagues, forbids nothing, and the client never sees it (`QuoteStream.HandledBy`, `QuoteStream.Assign`, `TraderPresence.PresentAt`) |
| Trader presence | A trader is present while the cockpit tab is visible and was used within the last minute; the cockpit reports it every 15 s, and when no trader reported for `Quoting:TraderAbsenceTimeout` (2 minutes, 0 turns it off) the desk halts itself, after a 30 s countdown with "I am here", and is resumed by hand (`TraderPresence`, `AbsenceWatch`, decision 0040) |
| Desk roles | Keycloak roles `client` (request, watch, hit, cancel a stream) and `trader` (blotter, pricing, pull, reject) carried by the `desk_roles` claim, required per hub method (`DeskRoles`) |
| Rejection | The trader declines an open request with a reason (`QuoteStream.Reject`) |
| Decision history | Every effective change of a request with its time and author (`StreamDecision`), the request itself always kept |
| Desk exposure | Net dollar delta per underlying and net vega per volatility point the desk holds from the trades it booked, per chain, greeks taken at the trade, expired chains forgotten; a trade taking it beyond its limit is refused, one reducing it never (`DeskExposure`, decision 0027) |
| Limit raise | One limit of the whole desk (net delta per underlying, net vega, vega per expiry, stress loss) raised to at most twice its usual value until midnight UTC: one trader asks with a reason, another approves, any trader declines or ends it early; kept with the desk state and written in the decision log (`LimitRaise`, `LimitRaises`, `DeskLimits`, decision 0079) |
| Desk stress | What the whole desk would gain or lose after each move of a grid of spot (−30 % to +30 %) and volatility (−10 to +25 points) moves, every option it holds valued again by the engine at the volatility of its strike plus the move, hedges included, the underlyings moving together; the worst loss is the worst of that grid; a chain that cannot be revalued is estimated from its delta and vega and named (`DeskBook`, `StressGrid`, `DeskStress`, `DeskStressGrain`, decision 0066); a trade taking the worst loss of the desk beyond its limit is refused, one that does not deepen it never (`StressLossLimit`, `UnitShocks`, decision 0067) |
| Value at risk | What the desk of today would have lost over one day, on each past day of spot and implied volatility of its underlyings: the loss exceeded one day in twenty and one in a hundred, the average of the worst hundredth and the five worst days; at least 250 days, the underlyings without a history named and left out (`ValueAtRisk`, `MarketHistoryMoves`, decision 0069) |
| Past crisis | The move of spot and implied volatility of bitcoin and ether over the days of May 2021, June 2022 and November 2022, applied at once to the book of today and told next to the value at risk, costliest first; informs, refuses nothing (`PastCrises`, decision 0070) |
| Stress hedge | The trade on the underlying, with at most one listed option of the expiries the desk holds, that leaves the smallest worst stress loss of an underlying once its cost (half the bid-ask spread) is added; whole contracts, within the size shown, an option sold only when the desk holds it; proposed beside the delta hedge in the positions, never sent (`StressHedging`, `StressHedge`, `IDeskStressGrain.ProposeHedgesAsync`, decision 0068) |
| Near expiry loss | What an expiry of the next two days would lose on average if the spot moved 5 % up or down, its delta hedged: what a delta hedge cannot cover when the delta changes fast; shown in the risk strip against an alert threshold, refuses nothing (`NearExpiryWatch`, decision 0072) |
| Desk hedge | A trader sends the proposed delta hedge of an underlying from the risk strip; the simulated venue fills it on the public order books of a live market, split across the cheapest levels with the fees of each venue kept apart from the price (`HedgeRoute`, decision 0074), a book quoted in tether being brought to dollars at the peg and set aside when the peg is lost or unknown (`VenueOrderBook.InDollarsAt`, decision 0088), at the composite spot otherwise, and the desk books it into its exposure without expiry, with its author (`DeskHedge`, `IHedgeVenue`, `SimulatedHedgeVenue`, decision 0042) |
| Desk position | Net quantity of one option the desk holds after its clients' trades (client buys, desk sells), with weighted average open price and realized profit and loss (`OptionPosition`); on the desk it is marked at the market mid and at the desk fair, and its profit and loss since a reference is explained by delta, gamma, vega, theta and the desk marks (`positionMarksOf`, `profitAndLossExplainOf`) |
| Booking | Recording an executed trade into the desk positions exactly once (`BookExecutedTrade`) |
| Result of the desk | What the options of the desk earned over a period, per underlying: their value at its end less their value at its start and the premiums paid, computed from the booked trades and the recorded mids; an option without a recorded price is counted, never priced at zero; hedges are not in it (`OptionMovement`, `UnderlyingResult`, `/v1/positions/result`, decision 0076) |
| Trade settlement | The premium of a trade paid in tokens from the buyer to the seller and the option delivered, in one transaction of the token ledger: neither happens without the other; a trade its buyer cannot pay waits and is settled as soon as the tokens are there; nothing settles while USDC has lost its peg (`SettlementOpening`, decision 0085) (`TradeSettlement`, `SettleTrades`, decision 0083) |
| Client margin | What a client who sold options must pledge in tokens: its worst debt over 21 moves of the spot (15 %) and of the volatility (10 points), options of one underlying covering each other move by move, against the pledged tokens after a haircut that follows the peg of USDC; a client short of it has one open margin call, at any hour, with an hour to answer; unmeasured while the market of an option sold is unknown, and then no pledge is released; traders follow it in the Tokens view of the cockpit, a client on its portfolio page from `/v1/accounts/mine` (`ClientMargin`, `MarginMoves`, `MarginCall`, `MeasureMargins`, `CallMargins`, decision 0086) |
| Issuance request | An issuance one person asked for and another person must approve within a day by sending the same order; until then no token exists (`IssuanceRequest`, `IssuanceStep`, decision 0087) |
| Account freeze | One trader stops every movement of a token account, even one never used, with a reason; only another trader lifts it; trades and results that need its tokens wait (`AccountFreeze`, `FreezeAccounts`, decision 0087) |
| Result at expiry | What an expired option is worth at its delivery price, paid in tokens by the desk to the client who bought it, or by the client who sold it, while the option leaves both accounts in the same transaction; a result its payer cannot pay waits (`ExpiryResult`, `SettleExpiredOptions`, decision 0084) |
| Token movement | A deposit of dollars, an issuance, a transfer or a redemption of the desk token, recorded once under the identifier its sender gave; the same identifier with other terms is refused (`TokenMovement`, `LedgerPage`, decision 0082) |
| Reserve | The dollars that back the tokens in circulation: every token has its dollar, the rest waits for its tokens; the audit compares the reserve, the accounts and the movements, and any gap stops the issuance, never a transfer nor a redemption (`TokenReserve`, `ReserveAudit`) |
| Expiry settlement | Closing an expired position at its intrinsic value against the Deribit delivery price, or the official close of the index for an index option (FRED, `DeliveryPricesByProduct`), at the expiry time of its product, booked as one trade with an id derived from the option and its expiry, so every replica may run it (`ExpirySettlement`, `SettleExpiredPositions`, decision 0035) |
| Recorded mid | Price of an option at a past instant: the median of the mids of the venues quoting both sides, each venue read at its latest quote of the five minutes before; an option no venue quoted both ways has no price (`OptionMid`, `ListOptionMids`) |
| Mark-out | How the market moved against the desk after a trade: the request reads the screen mid of its legs (the theoretical value when one-sided) 1 s, 10 s and 60 s after the trade, journals each point, and archives them with the settled request (`QuoteRequestSettled.MarkOuts`), kept by the request history and summed per client and horizon by quantity (`ClientMarkOuts`, `/requests/mark-outs`); per package, positive when the market moved the desk's way (`MarkOut`, `MarkOutSchedule`, decision 0038) |
| Client profit | What the desk earned with a client over a period: margin against the screen mid at the trade, market move over the next 60 s, less the cost of hedging the delta left to the desk at a cost the trader assumes; summed per client tier with the break-even spread, a proposal that changes no rule (`ClientProfit`, `ClientProfits`, `/requests/client-profits`, decision 0075) |
| Last look | Acceptance checks validity and the quote version; a replaced version is still served at the current price when that price is no worse for the client than the price seen (`AcceptanceRejection`) |
| Quoting backtest | Client requests replayed together in time order against recorded valuations by the code of the live request (`QuoteStream`, last look included), priced by one spread and skew or by the rules, client tiers, inventory lean and risk limits of a desk (`QuoteBacktestDesk`), for single options and packages; a request beyond the open requests or the quantity a client may have is refused at the door, and a hit beyond a risk limit ends its request unless the client takes the part the limits allow: the client hits the first price at or within the worst price it accepts, after its reaction time; the report gives the hit ratio, the edge against the desk fair, the mark-outs at 1 s, 10 s and 60 s, the partial fills and the peak exposure of one pricing setting (`QuoteBacktest`, plan item B2); the traded requests of a recorded day are replayed under up to four sets of rules, a request that ended without a trade being only counted since it says no price (`CompareQuotingRules`, `POST /v1/quoting-rules-comparisons` of the backtester) |
| Volatility smile | SVI curve fitted per expiry on out-of-the-money mid implied volatilities, plus a kernel-smoothed residual correction (`VolatilitySmile`, `SmileCalibration`) |
| 25-delta quotes | Risk reversal (call minus put) and butterfly (their mean minus at the money) of an expiry, read on the surface where the forward delta of the call and the put is a quarter (`DeltaQuotedVolatilities`) |
| Volatility surface | eSSVI total variance across every expiry of an underlying, free of static arbitrage by construction, computed in shadow next to the smiles that value (`VolatilitySurface`, `SurfaceCalibration`, `VolatilitySurfaceComparison`, decision 0016) |
| Market archive | A finished day of the market history written in Parquet, one file per kind, underlying and day (`kind=spot-ticks/underlying=BTC/day=2026-12-21/part.parquet`), exported once (a day already archived is not written again, a quiet day is archived empty), written to a temporary file then moved so a reader never sees half a file; spot ticks and option samples alike (`ExportMarketDay`, `MarketArchivePath`, `FileSystemMarketArchive`, decision 0054); the recorder archives every underlying it recorded on each finished day of the last week every night at 00:30 UTC (`--archive-market-days`, `ArchiveFinishedMarketDays`, chart `marketArchive`, off by default, a volume of its own) |
| Unlisted option | An expiry or strike no venue lists, valued for the desk on the volatility surface between the listed expiries at the interpolated futures carry, refused while the surface leaves the spreads; never a client price (`UnlistedOptionValuation`, decision 0031) |
| Market carry | Forward and discount factor implied by the put-call parity of near-the-money strikes; replaces the calibrated rate when 3 strikes are paired and the implied rate stays within 25 points of it, otherwise only the forward is read (`MarketCarry`) |
| Futures carry | Annual carry of an expiry implied by the futures or forwards the venues quote with their options, median of `ln(forward / index) / years`; used when the put-call parity is missing; read over at least a week so a few dollars of basis on a short expiry stay a few dollars, and smoothed from one revaluation to the next with a one-minute half-life (`FuturesCarry`, `ForwardCurve`, decision 0021) |
| Edge | Gap in ticks between the theoretical value and the closer executable side (ask to buy, bid to sell), negative inside the spread; ranked in the best opportunities panel; the engine tells the same edges and crossed markets of a chain somebody watches, at most five of each (`IOptionChainGrain.DescribeOpportunitiesAsync`, `OptionEdge`, `ChainOpportunities`), and a test keeps its taker fees equal to those of the desk |
| Decision log archive | The decisions of the requests settled on one finished day, written as one CSV file named after the SHA-256 of its content and never written over; a request archived late adds a second file for its day (`ArchiveDecisionLog`, `DecisionLogFile`, decision 0078) |
| Desk decision | A choice of a trader that touches the whole desk rather than one request (parameters forced or changed, for an underlying or one expiry; desk marks; a halt of the desk and its end; a raise of a limit asked, approved, declined or ended; an issuance of tokens asked or approved, a token account frozen or released): who, when, why, and the values before and after; published as `desk.decisions-taken`, kept once by the request history and written every night in a file of its own beside the decision log (`DeskDecisionTaken`, `DeskDecision`, `TraderPricingDecision`, `UntoldDeskMarks`, `UntoldDeskDecision`, decision 0078) |
| Allowed actions | What a reader may do with a request now, decided once on the server from its role, the status of the request, its executable price, whether it is a package and the halt of the desk: a client hits, cancels or asks again, a trader prices, shifts, pulls, resumes, rejects or says who handles it (`RequestActions`); the messages carry them so the desk keeps no copy of these rules (execution plan, H1) |
| Strategy | Package of 2 to 4 distinct listed options of one underlying, possibly across expiries (calendar), with ratios and directions, quoted and traded as one price; each leg is booked as its own trade with an id derived from the package trade (`QuotedStrategy`, `StrategyLeg`, `LegFill`) |
| Package delta hedge | A leg on the underlying added to a trade at the client's request, the units that cancel the delta of the options traded at the spot of the trade; recorded on the trade and taken into the desk exposure, never sent to a venue (`PackageDeltaHedge`, decision 0045) |
| Option route | How a quantity of one listed option would be split over the venues that list it: best price once the taker fee is paid, whole quantity steps of each venue, never more than the size it shows, compared with the cheapest single venue able to take it all; a reading of the pricing engine, nothing is sent (`OptionRoute`, `VenueTradingTerms`, `IOptionChainGrain.DescribeRouteAsync`, decision 0091) |
| Crossed market | Best bid of one venue above the best ask of another (`OptionMarketQuote.IsCrossed`); shown as it is with both venues, priced on the tightest two-way venue (`OptionChainPricingSheet.LatestPricingMarketQuotes`), listed as a cross-venue arbitrage only when the gap exceeds both taker fees (0.03 % of the underlying per leg, at most 12.5 % of the premium, desk `crossedMarkets`) |
| Instrument feed | What a feeder pair relays: the options and spot of one underlying, or one expiry of an underlying listing more than 5,000 contracts (`InstrumentFeed`) |
| Traded second | The trades one venue sent for one underlying in one second of its own time: volume, low, high, volume weighted price and count, published once the second is over and two seconds of grace have passed, never again for that second (`TradedVolumeBook`, `VenueTradedSecond`, topic `market-data.venue-traded-volume`, decision 0055); from Binance, Bitstamp, Bybit, Coinbase and Kraken; the `UnderlyingGrain` keeps the last 15 minutes, one second per venue whichever feeder sent it (the larger volume wins), read with `DescribeTradedVolumeAsync` (`RecentTradedVolume`); the market history keeps every one (`traded_seconds` hypertable, `RecordedTradedSecond`) |
| Feeder pair | Two consecutive feeder replicas (StatefulSet ordinal / 2) relaying the same instrument feeds, so a feed is always received twice (`FeederPair`) |
| Feed claim | The Valkey key naming the pair that relays a feed; taken by the first feeder to finish its round, renewed by both members, offered when the pair's rounds overrun (`ShareInstrumentFeeds`, ADR 0012) |
| What-if scenario | A trader's personal spot, volatility and time move applied to the desk greeks of the chain on screen, second order in spot; kept in that trader's browser, never sent to the desk nor to clients (desk `whatIfScenario`); a scenario can be saved under a name, and the quantity of underlying that improves the worst of the named shocks is proposed beside them (`namedShocks`) |
| Child order | The order a hedge sends to one venue for its share, within the worst price of that share, with its state: sent, unanswered, filled, filled in part or rejected with a reason; what is not filled goes to the other venues in three rounds at most, and the quantity of an order without an answer stays held until its venue tells what became of it, so a hedge never trades more than was asked (`ChildOrder`, `RoutedHedge`, `HedgeRouteGrain`, decision 0089) |
| Hedge routing | What the router did for one hedge: quantity asked, each order sent, resent or refused, and what it saved against the cheapest single venue able to take the whole quantity, fees included, on the books read when the first orders left; kept on the booked hedge and listed in the risk strip (`HedgeRoutingLine`, `RoutedHedge.SavedAgainstBestVenue`, decision 0092) |
| Hedge ledger | What the desk traded on each underlying per quarter of an hour over the last 26 hours: units, dollars paid, fees; gives what the hedges earned since midnight, the hedge a client takes with its options included (`HedgeLedger`, decision 0095) |
| Hedge order | A desk hedge worked over time as a parent order: one grain per order sends slices of its slicing schedule through the desk, each slice idempotent by its id, then sends what remains once past its deadline and expires with what it filled (a POV order never sends the rest at once: it keeps to its share, then expires); started from the risk strip and paused, resumed or cancelled there by a trader, who sees the latest orders the desk keeps (50) with what each allows now (`HedgeOrder`, `HedgeOrderGrain`, `HedgeOrder.AllowedActions`, decision 0052) |
| Slicing schedule | How a hedge worked over time reaches its quantity: TWAP in equal parts of its duration, VWAP along the volume recorded at the same hours of the five days before, in parts of five minutes (`VolumeProfile`, read when the order starts and kept with it; TWAP when none was recorded), POV as a share (0 to 50 %) of what the venues traded since the last slice, read from the traded seconds the underlying keeps and refused while no venue traded in the last minute; never beyond the limit price, never more than what remains, nothing after the deadline; its average fill is compared with the time and volume weighted prices of the period (`SlicingSchedule`, `ExecutionBenchmark`) |
| Hedge backtest | A hedge worked over time replayed on a recorded or synthetic market by the code of the live order (`HedgeOrder`), sliced at a fixed interval and filled at the last price quoted: what it filled, its average price, its slippage against the arrival price and the time and volume weighted prices of the period, and what remained at each slice (`HedgeBacktest`, plan item B3); a POV takes its share of the recorded traded seconds, each seen three seconds after it starts as live; on the recorded spot and traded volume of the market history by the service `Quoting.Backtester`, away from the silo: compared below the parameters of the cockpit, or read through the read-only MCP tool `backtest_hedge` (`HedgeBacktester` of the gateway, with the identity `desk-model-context` limited to `backtests.run`, decision 0059) |
| Study | The traded requests of one to fourteen finished days replayed in the background under up to four sets of pricing rules; every replica claims a day at a time, a day too busy for one replay is cut in parts that are added, five failed attempts leave the day unanswered; the report is kept thirty days for the trader who asked, one unfinished study at a time (`QuotingRulesStudy`, `StudyQuotingRules`, `POST /v1/quoting-rules-studies`, decision 0065) |
| Resting slice | A hedge slice left at a limit price on the venue instead of crossing the spread; it fills at its limit, only when the market trades through it (below a bid, above an offer), never more than the trade; an iceberg shows part of its size and shows the next part from its hidden size once the shown part has filled (`RestingSlice`, plan item A3); a trader rests a whole hedge with the `Resting` algorithm of a hedge order: a limit away from the market is required, the simulated venue fills it against the traded seconds in dollars (`IHedgeVenue.FillRestingAsync`), at most their volume, each read once 5 s old, and what remains at the deadline expires instead of crossing the market; a resting hedge order rests on each venue for its share of the volume traded over the last 15 minutes, split again at every slice, fills only on the trades of that venue and pays its maker fee (`RestingSplit`, decision 0090) |
| Trader question | What a trader asks its assistant, 1 to 4,000 characters, answered one at a time per trader whatever the replica; the conversation of the day is kept only when the answer ended, and nothing a trader or the model said is ever rewritten (`TraderQuestion`, `AnswerTrader`, decision 0033) |
| Daily token ceiling | Most model tokens a trader spends in one UTC day, read before each model call, every token charged including cached ones; an answer whose end never came is charged the most it could have written (`DailyTokenCeiling`, `QuestionBudget`) |
| Economic event | A release or a decision that can move the market, known by its kind, its instant and its source, never by a text (`EconomicEvent`); each source replaces what it announced itself, and a kind whose source was not read for two days is named as unavailable (`EconomicCalendar`, decision 0058) |
| Venue announcement | What a venue publishes that touches trading: a maintenance, an incident, a delisting or a contract change, read from its title; it concerns the underlyings the title names, and every underlying when trading is interrupted (`VenueAnnouncement`, decision 0058) |
| Trade signal | Edge of an out-of-the-money option at or beyond the trader's threshold in ticks; the strike is valued from its neighbours only so an outlier quote stands out; silent on stale, expired, crossed or tickless markets (desk `tradeSignalOf`) |

## Commands

```bash
dotnet build PricingDemo.slnx
dotnet test PricingDemo.slnx
dotnet test tests/Pricing.Entities.Tests -- --filter-method "*Put_call*"
dotnet run --project src/Platform/AppHost
dotnet run --project src/Platform/AppHost -- --Messaging:Transport=Redpanda
dotnet run --project src/Platform/AppHost -- --Messaging:Transport=Dapr
dotnet run --project src/Platform/AppHost -- --Messaging:Transport=EventHubs
dotnet run --project src/Platform/AppHost -- --Messaging:Transport=RabbitMq
dotnet run -c Release --project benchmarks/Pricing.Benchmarks -- --filter "*" --job short
cd tests/Pricing.Entities.Tests && dotnet stryker --project Pricing.Entities.csproj
node eng/addMigrationCommand.ts Instruments <MigrationName>
cd web && npm test && npm run lint && npm run build
cd desktop && cargo fmt --check && cargo clippy --all-targets --locked -- -D warnings && cargo test --locked   # the desktop shell and its rules (decision 0056)
dagger call checks --docker-socket=/var/run/docker.sock
dagger call publish-signed-images --registry=... --username=... --password=env:REGISTRY_PASSWORD --tag=... --identity-token=env:SIGSTORE_ID_TOKEN
helm template pricing deploy/helm/pricing-platform --set messaging.transport=Redpanda --set brokers.nats=false --set brokers.redpanda=true
docker run --rm -v "$PWD/deploy/helm/pricing-platform:/apps" helmunittest/helm-unittest -f 'tests/*_test.yaml' .
eng/workstation-tooling.sh install|status|uninstall   # on Windows inside WSL 2, after: winget configure --file deploy/workstation/windows.winget.yaml
mise run dev
mise run desk:stories   # the component kit in Storybook, every component in each state and theme, on http://localhost:6006
mise run site:dev       # the project site (Astro Starlight) with the docs of the working tree, on http://localhost:4321/PricingDemo/
mise run dev:simulated
mise run dev:token-network   # the simulated market with the desk token copied on a local test blockchain
mise run dev:assistant   # the desk assistant over a simulated model: no key, no billed call
mise run dev:tools
mise run platform:stop
mise run platform:start
mise run desk:e2e
DESK_URL=https://pricing.localtest.me:8443 mise run desk:e2e
mise run desk:load 50 120
mise run desk:load-backtests 50 240   # the same load beside backtests run without a pause
mise run desk:load-assistant 50 240   # the same load beside ten traders using the assistant, its model simulated
mise run platform:verify
mise run platform:check-delivery
mise run workstation:clean
mise run platform:create
mise run platform:update
mise run platform:monitoring on|off
mise run platform:profiling on|off
mise run platform:assistant on|off   # the desk assistant over a simulated model
mise run ci:integration [Project.IntegrationTests]
mise run ci:group static|contracts|dotnet|mutation|desk|integration|images|benchmarks|watches
mise run code:inspect [--record]
mise run code:clean
mise run workstation:hooks
mise run platform:resize
mise run platform:cluster-api [--apply]
mise run platform:clock
mise run platform:sync
mise run platform:open
mise run platform:k9s
mise run platform:destroy
node eng/deployLocalCommand.ts
dotnet dev-certs https --trust
node eng/smokeTestLocalCommand.ts
DESK_URL=https://pricing.localtest.me:8443 COOKIE_JAR=.local/trader.cookies node eng/smokeTestLocalCommand.ts
node eng/watchOptionChainCommand.ts https://localhost:5173 "<session cookie>" BTC 2026-12-25 15
```

Deployment is fully declarative in `deploy/helmfile.yaml.gotmpl` (environments `local`, `workstation`, `staging`, `production`); Argo CD renders that same Helmfile through its CMP plugin. The workstation cluster is declared with Cluster API (`deploy/cluster-api/`: ClusterClass, `Cluster`, CAAPH `HelmChartProxy` for Cilium and Argo CD, `ClusterResourceSet` for storage) on a dedicated Podman machine, pivoted to manage itself, and fed by an OCI artifact of `deploy/`. Workstation tools are pinned in `mise.toml`/`mise.lock`; never install a tool by hand or with brew in a script. Every chart change needs a helm-unittest case in `deploy/helm/pricing-platform/tests`. Secrets are generated inside the cluster once by External Secrets Operator (`Password` generator, `ExternalSecret` with `refreshPolicy: CreatedOnce`); the chart never renders a secret value, so renders are reproducible. Never use `lookup` or `rand*` in a chart: Argo CD and offline renders do not support `lookup`, so every render would rotate passwords. Third-party charts that generate a password when none is given (Grafana) get an `existingSecret` produced by External Secrets; `platform:verify` renders every environment twice and fails if the two renders differ. Never commit a secret.

Local development needs Podman (installed by `eng/workstation-tooling.sh`); Docker Desktop is not used. On Windows the whole workstation runs inside WSL 2 with rootful Podman (decision 0026). Dapr mode needs the Dapr CLI (`dapr init --slim`). Development identities: user `trader` / `trader` in the Keycloak realm `pricing`.

## Testing pyramid

| Project | Kind |
|---|---|
| `*.Entities.Tests`, `*.UseCases.Tests`, `MarketData.Tests`, `Gateway.Tests` | Unit, FsCheck properties for pricing maths (Black-Scholes values and greeks checked against QuantLib through QLNet, a test-only oracle), `FakeTimeProvider` for time |
| `Pricing.Grains.Tests` | Orleans `TestCluster` with two silos, including silo failure |
| `Messaging.ContractTests` | Same contract against real NATS, Redpanda, Dapr, Event Hubs and RabbitMQ (Testcontainers) |
| `Instruments.Api.IntegrationTests` | `WebApplicationFactory`, Postgres, NATS, signed JWTs, outbox end to end, two API pods on one database |
| `Gateway.IntegrationTests` | Two gateway instances sharing the session key ring in Valkey |
| `Architecture.Tests` | ArchUnitNET dependency and naming rules |
| `Concurrency.Tests` | Coyote systematic interleaving exploration |
| `web` | Vitest, Stryker JS |

Never use `Thread.Sleep` or fixed delays to wait for a condition: wait for the condition with a timeout. Always pass `TestContext.Current.CancellationToken`.

## Security and supply chain

- APIs validate JWT issuer, audience and lifetime; fallback policy denies anonymous access; scopes are endpoint policies documented in OpenAPI.
- Gateway is a BFF: tokens never reach the browser; `__Host-` cookie, `SameSite=Strict`, anti-forgery header `X-CSRF: 1` on `/api` calls.
- NuGet: audit of transitive packages fails the build, lock files with locked restore in CI, package source mapping, repository signature required (`nuget.config`).
- npm: `npm ci --ignore-scripts --engine-strict`, `npm audit signatures`, zero moderate vulnerability in production dependencies.
- CI: OSV-Scanner, gitleaks, Semgrep, Trivy for images and rendered manifests, CycloneDX SBOM, cosign keyless signature, SBOM, SLSA provenance and OpenVEX attestations (VEX informs, never silences a scan); Kyverno policy can require signed images.
- Containers are chiseled, non-root, read-only root filesystem, all capabilities dropped.

## Pitfalls already handled — keep them handled

@docs/pitfalls.md
