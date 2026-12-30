# Configuration

Services read ASP.NET Core configuration (JSON files, environment variables with `__` as separator, command-line arguments). Aspire passes its settings from the AppHost; Kubernetes from the Helm chart values. Defaults below come from the option classes in code.

## Every service

| Key | Default | Effect |
|---|---|---|
| `Messaging:Transport` | `Nats` | `Nats`, `Redpanda`, `Dapr`, `EventHubs` or `RabbitMq`, for every service of a platform |
| `Authentication:Authority` | `http://localhost:8080/realms/pricing` | Keycloak realm that issues and validates tokens |
| `Authentication:ClientDirectory:Issuer`, `:Authority`, `:Audience` (APIs) | `""` | Second directory the APIs accept tokens from, for clients who sign in elsewhere than the desk; all three or none, and its tokens reach only the scopes declared open to clients |
| `Authentication:DeskRolesFrom` (gateway) | `UserInfo` | Where the desk roles are read at sign-in and every 5 minutes: the user info endpoint (Keycloak, claim `desk_roles`) or, with `IdentityToken`, a renewed identity token (Entra ID, claim `roles`) |
| `Authentication:ApiScopePrefix` (gateway) | `""` | Put before each API scope asked at sign-in; Entra ID names them `api://<application>/<scope>` |
| `Authentication:Audience` | per API (`instruments-api`, `pricing-parameters-api`, `positions-api`) | Expected token audience |

### Messaging transports

| Key | Default | Effect |
|---|---|---|
| `Messaging:Nats:StreamReplicas` | `1` | JetStream stream replicas (3 in the chart) |
| `Messaging:Nats:StreamMaxAge` | `7.00:00:00` | Retention of durable streams |
| `Messaging:Nats:AcknowledgementTimeout` | `00:00:30` | Redelivery after a missing acknowledgement |
| `Messaging:Nats:MaximumDeliveryAttempts` | `-1` | No cap in the broker: the consumer moves a message to the dead letters after 20 attempts |
| `Messaging:Nats:RedeliveryDelay` | `00:00:01` | Delay before a negatively acknowledged message comes back |
| `Messaging:Redpanda:BootstrapServers` | `localhost:9092` | Brokers |
| `Messaging:Redpanda:PartitionCount` | `6` | Partitions per provisioned topic |
| `Messaging:Redpanda:ReplicationFactor` | `1` | Replication of provisioned topics |
| `Messaging:Redpanda:InstanceId` | machine name | Consumer group of broadcast subscriptions |
| `Messaging:Redpanda:DurableRetention` | `7.00:00:00` | Retention of durable topics |
| `Messaging:Redpanda:RedeliveryDelay` | `00:00:01` | Delay before rewinding to an unacknowledged offset |
| `Messaging:Redpanda:AcknowledgementCommitInterval` | `00:00:01` | Acknowledged offsets are stored at once and committed together at this interval (and on close) |
| `ConnectionStrings:messaging` (Event Hubs) | none | Namespace connection string (`Endpoint=sb://<namespace>.servicebus.windows.net/;SharedAccessKeyName=…;SharedAccessKey=…`), the SASL password of the Kafka endpoint; from a `Secret` in the chart (`messaging.eventHubs.connectionStringSecret`) |
| `Messaging:EventHubs:KafkaEndpoint` | `<namespace>:9093` (`:9092` for the emulator) | Kafka endpoint when it differs from the namespace (private link, published emulator port); the emulator advertises the endpoint written in the password, so it is written there too |
| `Messaging:EventHubs:InstanceId`, `RedeliveryDelay`, `AcknowledgementCommitInterval` | as Redpanda | Same meaning as for Redpanda; topics are never provisioned by the services |
| `ConnectionStrings:messaging` (RabbitMQ) | `amqp://guest:guest@localhost:5672` | Broker, user and virtual host (`amqps://` for TLS); from a `Secret` in the chart (`messaging.rabbitMq.connectionStringSecret`, key `connection-string`) |
| `Messaging:RabbitMq:QueueReplicas` | `1` | Members of each quorum queue and history (3 in the chart) |
| `Messaging:RabbitMq:DurableRetention` | `7.00:00:00` | How long the history of a durable topic is kept for a group that starts later |
| `Messaging:RabbitMq:HistorySegmentBytes` | `20000000` | Size of the history files; the oldest file goes once it is wholly past the retention |
| `Messaging:RabbitMq:LatestValueLifetime` | `00:00:05` | Age at which an unread price leaves its queue |
| `Messaging:RabbitMq:UnusedLatestValueQueueLifetime` | `00:05:00` | Time after which the price queue of a group nobody reads any more is removed |
| `Messaging:RabbitMq:UnacknowledgedMessages` | `100` | Messages a consumer holds before acknowledging |
| `Messaging:RabbitMq:Heartbeat` | `00:00:15` | How often the connection proves it is alive |
| `Messaging:Dapr:CompetingPubSubName` | `messaging` | Dapr component for competing subscriptions |
| `Messaging:Dapr:BroadcastPubSubName` | `messaging-broadcast` | Dapr component for broadcast subscriptions |
| `Messaging:Dapr:MessageHandlingTimeout` | `00:00:30` | Handling time before Dapr retries |

### Outbox (Instruments, PricingParameters)

Every pod dispatches the outbox every 250 ms, 100 events per round, with `FOR UPDATE SKIP LOCKED` (`OutboxDispatcherOptions` defaults, not bound to configuration). An event the broker refuses is kept and tried again after 1 s, then twice as long up to a minute, while the others leave; after three refusals in a row the round stops, since the broker is then likely unreachable. Events sent more than seven days ago are purged every hour.

## Market data feeder

| Key | Default | Effect |
|---|---|---|
| `MarketData:Symbols` | `BTC`, `ETH` | Underlyings followed (`SOL`, `XRP`, `DOGE`, `BNB`, `AVAX`, `TRX`, `HYPE` are supported) |
| `MarketData:Sources` | `Deribit`, `Binance`, `Bybit`, `Okx`, `Coinbase`, `Kraken`, `Bitstamp` | Spot venues; `Simulated` produces geometric Brownian motion paths for load tests, and quotes every option of the simulated venue (`simulated`) |
| `MarketData:SimulatedOptions` | every second, BTC and ETH, the grid of `Catalogs:Simulated` | Quotes of the simulated venue: each option valued with Black at the volatility of its simulated spot and at that spot at the instant of the quote, bid and ask 2 % (at least one tick of 0.5) around the value, 10 contracts each side; the grid (`Underlyings`, `WeeklyExpiries`, `MonthlyExpiries`, `LowestStrikeShare`, `HighestStrikeShare`) must match the one of Instruments so the symbols meet |
| `MarketData:Relay:PublicationInterval` | `00:00:00.100` | Spot publication cadence (only venues whose tick changed) |
| `MarketData:Sharing:Enabled` | `false` | Feeder pairs share the instrument feeds through claims in Valkey (ADR 0012); off, every feeder relays the configured underlyings. On in `local` and `workstation` (`services.marketDataFeeder.sharing`, StatefulSet of 2 × `pairs`) |
| `MarketData:Sharing:ReplicaOrdinal` | `0` | Replica number, from the `apps.kubernetes.io/pod-index` label; replicas `2n` and `2n + 1` form pair `n` |
| `MarketData:Sharing:LargestUnsplitUnderlying` | `5000` | An underlying listing more traded contracts is shared expiry by expiry |
| `MarketData:Edge:Enabled`, `MarketData:Edge:Partitions` | `false`, `64` | Feeder pairs forward one copy of each chain on `market-data.option-chain-quotes`, each member covering the other (ADR 0013); feeders then publish on `market-data.option-chain-quotes.pNNN`. Needs sharing; `services.marketDataFeeder.edge` in the chart, off everywhere by default |
| `MarketData:Edge:CoverDelay`, `MarketData:Edge:PairLiveness` | `00:00:00.050`, `00:00:03` | How long the partner waits before forwarding a copy itself; how long a pair stays alive without renewing its Valkey key |
| `ConnectionStrings:market-data-claims` | — | Valkey holding the feed claims (the Orleans membership store on Kubernetes) |
| `InternalServices:InstrumentsGrpc`, `ServiceAuthentication:*` | — | Catalogue of traded expiries (`ListTradedExpiries`) read with the `market-data-feeder` machine identity and the `instruments.read` scope |
| `MarketData:OptionQuotesRelay:PublicationInterval` | `00:00:00.250` | Option chain publication cadence (only chains whose market changed; every 30 s for liveness otherwise) |
| `MarketData:Streaming:Delivery` | `RealTime` | `RealTime` (WebSocket) or `Polling` (REST) for venue spots |
| `MarketData:Streaming:SilenceTimeout` | `00:01:00` | A silent venue connection is dropped and reconnected |
| `MarketData:Streaming:ReconnectionDelay` | `00:00:02` | Delay before reconnecting |
| `MarketData:Streaming:KeepAliveInterval` | `00:00:15` | WebSocket keep-alive |
| `MarketData:Streaming:ApplicationPingInterval` | `00:00:20` | Application-level ping for venues that need one |
| `MarketData:Polling:PollingInterval` | `00:00:01` | Spot polling cadence when `Delivery=Polling` |
| `MarketData:OptionQuotes:Delivery` | `RealTime` | `RealTime` (WebSocket tickers) or `Polling` (REST) for option quotes |
| `MarketData:OptionQuotes:WebSocketAddress` | `wss://www.deribit.com/ws/api/v2` | Deribit endpoint |
| `MarketData:OptionQuotes:PollingInterval` | `00:00:05` | Option quote polling cadence |
| `MarketData:OptionQuotes:SilenceTimeout` | `00:01:00` | Silent option connection dropped and reconnected |
| `MarketData:OptionQuotes:ConnectionSpacing` | `00:00:00.500` | Delay between connections to one venue (OKX accepts three per second) |
| `MarketData:OptionQuotes:ChannelsPerSubscription` | `400` | Channels per subscription request |
| `MarketData:OptionQuotes:ChannelsPerConnection` | `1000` | Channels per connection |
| `MarketData:OptionQuotes:BufferedUpdates` | `10000` | Bounded buffer between the socket readers and the book |
| `MarketData:Simulated:QuoteInterval` | `00:00:00.050` | Simulated tick cadence; every quote is stamped at the start of its interval |
| `MarketData:Simulated:RandomSeed` | `42` | The simulated spot is a function of the instant and of this seed (`SimulatedSpotPath`): it wanders around `InitialPrice` (about 0.25 % for BTC) and every feeder, every run and every day read the same price at the same instant |

## Instruments

| Key | Default | Effect |
|---|---|---|
| `Catalogs:Symbols` | same list as `MarketData:Symbols` | Underlyings imported from the venue catalogs |
| `market.simulated` (chart), `simulatedMarket` (environment) | `false`, `true` in `local` | Overlays the configuration files of Instruments, PricingParameters and the feeders so the whole platform runs on the simulated market; the `local` environment, which the release installs on k3s, uses it so its install test never depends on a live venue |
| `Catalogs:Simulated:Enabled` | `false` | Replaces every venue catalog with a simulated venue (`simulated`, symbols `SIM-BTC-25DEC26-60000-C`): the next `WeeklyExpiries` Fridays (4) and the last Friday of the next `MonthlyExpiries` months (2), a call and a put every `StrikeStep` from `LowestStrikeShare` (0.5) to `HighestStrikeShare` (1.5) of the `ReferencePrice` of each underlying (BTC 60,000 by 1,000, ETH 3,000 by 50); the same day always lists the same chains, so end-to-end tests run without a live venue |
| `MarketSources:Simulated:Enabled` | `false` | Calibration reads `Volatilities` (BTC 0.55, ETH 0.7) and `RiskFreeRate` (0.04) instead of Deribit DVOL, Binance and FRED |

The reconciliation runs every 15 minutes as a CronJob in Kubernetes, and on demand from the desk (**Synchronize**). A second CronJob purges chains expired for more than 90 days.

## Pricing silo

| Key | Default | Effect |
|---|---|---|
| `Pricing:SpotConflationInterval` | `00:00:00.100` | Spot conflation before a chain is marked changed |
| `Pricing:RevaluationInterval` | `00:00:00.250` | A chain is revalued at most once per interval, only while traders watch it |
| `Pricing:TimeDecayRevaluationInterval` | `00:00:01` | Revaluation for the passage of time without any market change |
| `Pricing:SpotStalenessThreshold` | `00:00:05` | Older spot: theoretical values are flagged stale |
| `Pricing:VenueQuoteStalenessThreshold` | `00:00:10` | Older venue spot: the venue no longer contributes to the composite |
| `Pricing:VenueOptionQuoteStalenessThreshold` | `00:02:00` | A venue whose option chains were not refreshed is forgotten by pricing |
| `Pricing:MarksReasonThresholdInPoints` | `2` | A desk marks change larger than this, on the ATM or the skew shift, needs a reason (`ReasonRequired`), is logged and counted as large |
| `Pricing:MarksMaximumChangeInPoints` | `10` | A larger desk marks change is refused (`ChangeTooLarge`) and made in steps; going back to the market is always allowed |
| `Pricing:DecisionLogRetry`, `Quoting:DecisionLogRetry` | `00:00:30` | How often a change of the desk marks, or a halt of the desk, the broker did not take is published again for the decision log |
| `Pricing:MarksLifetime` | `1.00:00:00` | Desk marks go back to the market this long after they were set, with a revision by `desk-marks-lifetime` |
| `InternalServices:InstrumentsGrpc`, `InternalServices:PricingParametersGrpc` | `https://instruments-api`, `https://pricing-parameters-api` | gRPC addresses (Aspire service discovery, `dns:///` addresses for client-side round robin in Kubernetes) |
| `InternalServices:CallDeadline` | `00:00:05` | Deadline of every internal gRPC call |
| `ServiceAuthentication:ClientId`, `ServiceAuthentication:ClientSecret` | `pricing-engine` | Client credentials of the silo for gRPC calls |

### Quoting (hosted by the silo)

| Key | Default | Effect |
|---|---|---|
| `Silo:Role` | `PricingAndQuoting` | What the silo hosts: prices and quotes, `Pricing` or `Quoting` only. Set by the chart (`services.quotingSilo.enabled`) and by Aspire (`Silo:QuotingOnItsOwn=true`); every role needs at least one silo |
| `Pricing:StablecoinBasisRefreshInterval` | `00:00:05` | How often each underlying reads the tether basis from the `USDT` underlying grain |
| `Pricing:StablecoinBasisUnderlying` | `USDT` | Underlying grain whose composite spot is the tether basis (Kraken and Coinbase `USDT/USD`). The pegs the risk strip shows (USDC, USDT, EURC) and their thresholds are rules of the code (`StablecoinPeg`), not settings |
| `Quoting:RequestMemory` (`quoting.requestMemory` in the chart) | `Journal` | How a request for stream is kept: `Journal` (Orleans Journaling, still an alpha package) or `Snapshot` (one JSON record per request in the `quoting` grain storage, [decision 0029](decisions/0029-exit-plan-from-alpha-orleans-journaling.md)). Change it between two desk sessions: open requests are not carried from one to the other, and every silo must use the same |
| `Quoting:StreamLifetime` | `00:02:00` | A request for stream expires after this time |
| `Quoting:QuoteValidity` | `00:00:02` | Validity of an executable quote |
| `Quoting:RefreshInterval` | `00:00:00.250` | Repricing cadence of open requests |
| `Quoting:AutoPricingRules` | none | Automatic pricing a request opens with: a list of `UnderlyingSymbol` (empty for every underlying), `MinimumQuantity`, `HalfSpreadInTicks`, `SkewInTicks`, `MinimumEdgeInTicks` (the half spread is widened until neither side comes closer than that to the desk fair, skew included), `EventWideningInTicks` (added to the half spread around an economic event, 0 by default, at most 50), `MinimumAbsoluteDelta` and `MaximumAbsoluteDelta` (a rule for a delta band applies to a single option once it is first valued, wins over the rules without a band, and never replaces a price the trader touched); once a trader saves rules from the cockpit, the desk grain keeps them in durable desk state and they replace this setting until changed again; the rule of the underlying wins over the rule for every underlying, then the largest `MinimumQuantity` the request reaches; the request records it as a decision of `auto-pricing rules`, the trader still overrides it |
| `Quoting:WideningBeforeAnEvent`, `Quoting:WideningAfterAnEvent` | `00:10:00` | How long before and after an economic event a rule with `EventWideningInTicks` widens its prices, at most two hours each |
| `Quoting:MaximumQuantity` | `1000` | Largest quantity a client may request |
| `Quoting:MaximumPremiumPerTrade` | `5000000` | Largest premium of one trade, in dollars |
| `Quoting:MaximumOpenStreamsPerClient` | `10` | Open requests per client |
| `Quoting:MaximumNotionalPerTrade` | `50000000` | Largest underlying notional of one trade, in dollars |
| `Quoting:MaximumVegaPerVolatilityPointPerTrade` | `100000` | Largest vega of one trade, in dollars per volatility point |
| `Quoting:MaximumNetDollarDeltaPerUnderlying` | `5000000` | Largest net dollar delta the desk holds on one underlying; a trade taking it further is refused (`NetDeltaTooLarge`), one reducing it never; two traders can raise it, like the other limits of the desk, to at most twice this value until midnight UTC (decision 0079) |
| `Quoting:MaximumNetVegaPerVolatilityPoint` | `250000` | Largest net vega of the whole desk, in dollars per volatility point (`NetVegaTooLarge`) |
| `Quoting:MaximumNetVegaPerExpiry` | `150000` | Largest net vega on one expiry of one underlying, in dollars per volatility point; a trade taking it further is refused (`ExpiryVegaTooLarge`), one reducing it never (decision 0071) |
| `Quoting:NearExpiryHorizon` | `2.00:00:00` | How long before its expiry the risk strip watches what an expiry loses on a move of the spot (decision 0072) |
| `Quoting:NearExpiryLossToWarnAt` | `100000` | Loss, in dollars, once the delta is hedged and the spot has moved 5 %, against which that expiry is shown; nothing is refused |
| `Quoting:MaximumStressLoss` | `5000000` | Largest loss of the whole desk, in dollars, over its stress scenarios; a trade taking it further is refused (`StressLossTooLarge`), one that does not deepen it never (decision 0067) |
| `Quoting:StressMeasureInterval` | `00:00:10` | How often the desk is revalued under stress |
| `Quoting:ValueAtRiskMeasureInterval` | `00:01:00` | How often the value at risk is measured again, when a trader looks at it, past crises included (decisions 0069 and 0070) |
| `Quoting:MarketDaysRefreshInterval` | `01:00:00` | How often the daily history of an underlying is read again for the value at risk |
| `Quoting:StressHedgeOptionsPerChain` | `40` | How many options closest to the spot are tried per expiry to reduce the worst loss (decision 0068) |
| `Quoting:HedgeOrderBooks:Enabled` | `false` | Fills hedges on the public order books of Kraken, Coinbase, Bitstamp, OKX, Binance and Bybit instead of the composite spot; on for a live market in the chart (`quoting.hedgesOnOrderBooks`) and under Aspire, never on a simulated one (decisions 0074 and 0088) |
| `Quoting:AwaitedHedgeRetry` | `00:00:05` | How often the desk asks again what became of a hedge a venue has not answered (decision 0089) |
| `Quoting:HedgeOrderBooks:Simulated` | `false` | Hedges meet simulated order books of the same venues around the composite spot, with their taker fees; on for a simulated market in the chart and under Aspire, refused together with `Enabled` ([decision 0093](decisions/0093-a-simulated-market-has-simulated-order-books.md)) |
| `Quoting:HedgeOrderBooks:RefusingVenue` | none | A venue of the simulated order books that refuses every order, so that a refusal and the order sent again are seen on the screens; the platform of the CI sets OKX (`quoting.simulatedVenueRefusingOrders`) |
| `Quoting:HedgeOrderBooks:ReadTimeout` | `00:00:02` | A venue whose book is not read within this time is left out of the hedge |
| `Quoting:HedgeOrderBooks:TakerFees` | `Kraken` 0.008, `Coinbase` 0.006, `Bitstamp` 0.004, `OKX` 0.001, `Binance` 0.001, `Bybit` 0.001 | Taker fee of each venue as a share of the amount traded; set the fees of your own volume tier |
| `Quoting:HedgeOrderBooks:MakerFees` | `Kraken` 0.004, `Coinbase` 0.004, `Bitstamp` 0.003, `OKX` 0.0008, `Binance` 0.001, `Bybit` 0.001 | Maker fee of each venue, paid by a resting hedge; a venue without one gets no part of it (decision 0090) |
| `Quoting:StressHedgesProposed` | `5` | How many hedges with an option are proposed |
| `Quoting:TradeStressTimeout` | `00:00:00.500` | How long a hit waits for the engine to value its options under stress before estimating them from their greeks |
| `Quoting:SettledStreamRetention` | `00:05:00` | How long a settled request stays visible |

### Decision log archive (`RequestHistory.Api --archive-decision-log`)

| Key | Default | Effect |
|---|---|---|
| `RequestHistory:DecisionLog:BlobContainer` | none, required | Address of the Azure Blob container that keeps the decision log, `https://<account>.blob.core.windows.net/<container>` (chart: `decisionLogArchive.blobContainer`), written with the identity of the job |
| `RequestHistory:DecisionLog:DaysToCatchUp` | `7` | Finished days read again at each run; a day already archived is not written again |

### Market archive (`MarketHistory.Recorder --archive-market-days`)

| Setting | Default | Effect |
|---|---|---|
| `MarketHistory:Archive:Directory` | none | Directory the finished days are written into, a volume of the chart (`marketArchive.storage`) |
| `MarketHistory:Archive:BlobContainer` | none | Address of the Azure Blob container written instead, `https://<account>.blob.core.windows.net/<container>` (chart: `marketArchive.blobContainer`); the identity of the job (`marketArchive.azureClientId`, or `marketArchive.azureClientIdSecret` for the secret, key `client-id`, the Azure operator writes; the `azure-foundations` chart declares all of it) needs the role *Storage Blob Data Contributor* on it and a federated credential for the service account `market-history-recorder-archive`. A directory and a container are never both set |
| `MarketHistory:Archive:DaysToCatchUp` | `7` | Finished days looked at each night; a day already archived is not written again |

### Backtester (`Quoting.Backtester`)

| Key | Default | Effect |
|---|---|---|
| `InternalServices:MarketHistoryGrpc` | none | gRPC address of the market history; without it every comparison answers 503 |
| `InternalServices:RequestHistoryGrpc` | none | gRPC address of the request history; with the market history it turns the comparison of quoting rules on, which answers 503 otherwise |
| `InternalServices:InstrumentsGrpc`, `InternalServices:PricingParametersGrpc` | service discovery | The chain as it was listed and the current pricing parameters, read to value a recorded chain again |
| `ConnectionStrings:desk-state` | none | Valkey store keeping the studies of pricing rules over several days; without it, or without a request history, studies answer 503 |
| `Pricing:*`, `Quoting:*` | as the silo | Cadence, lifetimes and risk limits of the replayed desk: give the backtester the values of the silo when they are changed |
| `ServiceAuthentication:ClientId`, `ServiceAuthentication:ClientSecret` | `quoting-backtester` | Client credentials used to read the market history (`market-history.read`) and, to compare quoting rules, `request-history.read`, `instruments.read` and `pricing-parameters.read` |

## Gateway

| Key | Default | Effect |
|---|---|---|
| `ServiceAuthentication:ClientId`, `ServiceAuthentication:ClientSecret` | `desk-model-context` | Client credentials the MCP tool `backtest_hedge` calls the backtester with (`backtests.run` only); without them the tool fails, the rest of the gateway works |
| `Authentication:Authority`, `Authentication:ClientId` | realm `pricing`, `pricing-gateway` | OIDC code flow of the BFF |
| `ReverseProxy:Routes`, `ReverseProxy:Clusters` | `/api/instruments`, `/api/pricing-parameters`, `/api/positions` | YARP routes to the APIs, the user token forwarded |
| `Gateway:Audience` | `Cockpit` | `Client` maps only the client hubs (request, watch, accept, cancel a stream; stream a chain without desk measures; venues) and no desk assistant: trader methods do not exist on that host (decision 0030); an unknown value stops the gateway |
| `Gateway:RequestLimits:RequestsPerSecond` | `50` | HTTP token bucket per trader |
| `Gateway:RequestLimits:RequestBurst` | `100` | HTTP burst per trader |
| `Gateway:RequestLimits:HubInvocationsPerSecond` | `20` | Hub invocations per trader |
| `Gateway:RequestLimits:HubInvocationBurst` | `40` | Hub burst per trader |
| `Gateway:RequestLimits:MaximumHubMessageBytes` | `32768` | Largest hub message accepted |
| `OptionChainFeeds:MinimumReconnectionDelay` | `00:00:00.200` | First delay before reconnecting to a chain grain (jittered, exponential) |
| `OptionChainFeeds:MaximumReconnectionDelay` | `00:00:10` | Longest reconnection delay |
| `ClientSite:ShowsVenueQuotes` | `false` (`true` in Development) | Whether clients see the venues' market: bid, ask, sizes, venue names, implied volatilities of the quotes, spot per venue, and the screen a request is priced against. Off until a licence covers redistribution ([feed licences](feed-licences-2026-12-17.md)); traders always see it |
| `ClientSite:OffersApi` | `false` (`true` under Aspire, `components.clientApi` in the Helmfile environments) | Serves the [client API](client-api.md) under `/v1` on the client host, and its document at `/v1/openapi.json`. Read by the client gateway only |
| `ClientSite:OffersSimpleMode` | `true` (`components.clientSimpleMode` in the Helmfile environments) | Offers the simple mode of the client site beside the whole chain; `false` for professional clients. Read by the client gateway only |

Limits are held per pod, a deliberate approximation ([decision 0005](decisions/0005-rate-limits-per-pod.md)).

## Market news

Read by `MarketNews.Api` ([decision 0058](decisions/0058-the-desk-follows-the-news-in-a-market-news-context.md)).

| Key | Default | Effect |
|---|---|---|
| `MarketNews:FredApiKey` | none | Free key of [FRED](https://fred.stlouisfed.org/docs/api/api_key.html), for the dates of inflation and employment; without it those two are shown as unavailable and the rest works |
| `MarketNews:CalendarRefreshInterval` | `06:00:00` | How often each replica reads the economic calendar |
| `MarketNews:AnnouncementsRefreshInterval` | `00:05:00` | How often each replica reads the announcements of the venues |

Where the key goes, never in a file of the repository:

- **Aspire** (`mise run dev`): `dotnet user-secrets set "MarketNews:FredApiKey" "<key>" --project src/Platform/AppHost`.
- **Kubernetes**: a secret the service reads when it exists, then a restart. `read -rs` keeps the key out of the history of the shell.

  ```bash
  read -rs FRED_KEY
  kubectl create secret generic pricing-platform-market-news-fred --namespace pricing --from-literal=api-key="$FRED_KEY"
  unset FRED_KEY
  kubectl rollout restart deployment/market-news-api --namespace pricing
  ```

  `marketNews.fredKeySecret` names another secret, which holds the key under `api-key`.
- **Azure**: in the Key Vault ([guide](azure-setup.md#5-fill-the-key-vault)), under the name given by `FRED_KEY_VAULT_SECRET`.

The same key gives the pricing parameters the VIX and the 3-month Treasury rate (`MarketSources:Fred:ApiKey` of `PricingParameters.Api`). Without it the rate is read from the public page of FRED and the S&P 500 has no calibrated volatility. It also gives the positions the official close of the S&P 500 (`Settlement:Fred:ApiKey` of `Positions.Api`), at which its expired options settle; without it they stay open, visibly expired. Aspire passes the key to the three services.

## Result of the desk

`InternalServices:MarketHistoryGrpc` (`Positions.Api`, none by default) is the gRPC address of the market history the result of the desk is priced with; without it every option held is counted as not measured. The history is read with the token of the trader who asks, so the positions need no client credentials.

## Index options from Alpaca

Real S&P 500 options for the personal use of the key's owner ([decision 0061](decisions/0061-index-options-are-read-from-alpaca-for-personal-use.md)). Off without a key and on a simulated market. Under Aspire the two secrets reach the feeder and the instruments service; the Helm chart does not carry them.

| Key | Default | Effect |
|---|---|---|
| `MarketData:Alpaca:ApiKeyId`, `MarketData:Alpaca:ApiSecretKey` | none | Key of an Alpaca paper account; user secrets of `src/Platform/AppHost` |
| `MarketData:Alpaca:IndexPollingInterval` | `00:00:02` | How often the level of the index is read |
| `MarketData:Alpaca:OptionPollingInterval` | `00:00:15` | How often the option quotes are read |
| `Catalogs:Alpaca:ApiKeyId`, `Catalogs:Alpaca:ApiSecretKey` | none | The same key, for the listing of the contracts by `Instruments.Api` |

## Token ledger on a test network

| Key | Default | Effect |
|---|---|---|
| `TokenNetwork:Address` | none | JSON-RPC address of an Ethereum test network. Without it the ledger has no copy and `GET /v1/reserve/network` answers 404. Only Anvil, Sepolia, Base Sepolia and Hoodi are accepted ([decision 0100](decisions/0100-the-token-is-copied-on-a-test-network.md)) |
| `TokenNetwork:SignerSecret` | none | Secret of at least 32 characters, the same for every replica, from which the signer and the addresses of the accounts are derived. Another secret starts another copy |

The chart has no value for them yet: they are set by Aspire (`--TokenLedger:OnATestNetwork=true`).

## Trader agent

The assistant of [decision 0033](decisions/0033-one-trader-agent-per-trader-in-our-own-host.md). Read by `TraderAgent.Api`, deployed only where the assistant is turned on ([below](#desk-assistant)).

| Key | Default | Effect |
|---|---|---|
| `TraderAgent:Enabled` | `false` | Turns the assistant on; it then needs a Foundry resource, or a simulated model |
| `TraderAgent:SimulatesTheModel` | `false` | Answers without any model, for tests and to try the assistant: a question names a tool and its arguments (`describe_spot {"underlyingSymbol":"BTC"}`), the desk is really read and the actions really proposed. Refused beside a Foundry resource |
| `TraderAgent:FoundryResource` | none | Name of the Microsoft Foundry resource (`https://<name>.services.ai.azure.com`) |
| `TraderAgent:FoundryApiKey` | none | Key of that resource, from a secret; without one the pod signs in with its Azure identity |
| `TraderAgent:Model` | `claude-opus-5-5` | Name of the Claude deployment; a deployment hosted on Azure, as decision 0033 requires |
| `TraderAgent:RefusalFallbackModel` | `claude-opus-4-8` | Deployment that answers when the model declines a question, needed in the same resource; empty turns the fallback off |
| `TraderAgent:Effort` | `Medium` | `Low`, `Medium`, `High` or `ExtraHigh` |
| `TraderAgent:MostOutputTokensPerModelCall` | `32000` | Longest output of one model call, thinking included |
| `TraderAgent:DailyTokensPerTrader` | `500000` | Tokens a trader spends in one UTC day, cached ones included; read before each model call, so the last call may pass it |
| `TraderAgent:MostModelCallsPerQuestion` | `12` | Model calls one question may take |
| `TraderAgent:LongestAnswer` | `00:03:00` | An answer is stopped after this time |
| `TraderAgent:Actions:<action>:Autonomy` | `Off` | What the assistant may do at most with `PullPrice`, `ResumePrice`, `WidenSpread`, `NarrowSpread`, `ShiftVolatility`, `ChangeDeskMarks` or `HaltDesk`: `Off`, `Propose` (the trader approves each one), `Bounded` (alone up to the bound, proposed beyond) or `Auto`; an action has a ceiling of its own that no setting raises. This is the most a trader may choose (`PUT /v1/assistant/actions/settings`): until a trader chooses, an action the desk opened is only proposed. Chart value `traderAgent.actions` |
| `TraderAgent:Actions:<action>:Bound` | `0` | Largest change made alone under `Bounded`: ticks of half spread, or volatility points |
| `TraderAgent:ApprovalTimeout` | `00:00:30` | A proposal the trader has not decided on by then expires |
| `TraderAgent:MostActionsPerMinute` | `10` | Actions proposed or run for one trader in a minute; withdrawing a price and halting the desk never wait |
| `TraderAgent:PauseBetweenActionsOnARequest` | `00:00:10` | The assistant leaves a request alone for this long after an action on it |
| `TraderAgent:WatchesTheDesk` | `false` | Lets the assistant speak first: while a trader who ticked "Tell me" is present with the assistant open, it compares the desk with its last look and is told what is new (an exposure near its limit, a venue gone silent, a request opened, desk marks about to go back to the market). Each such answer spends tokens of the trader's daily ceiling |
| `TraderAgent:LookInterval` | `00:00:15` | How often the cockpit asks for a look; a look that finds nothing new calls no model |
| `TraderAgent:WatchedUnderlyings` | BTC, ETH | Underlyings whose venues and desk marks are watched |
| `TraderAgent:WatchedShareOfALimit` | `0.8` | Share of an exposure limit from which it is told |
| `TraderAgent:NoticeBeforeMarksEnd` | `00:30:00` | How long before they go back to the market the desk marks of an expiry are told |
| `TraderAgent:MostEventAnswersPerHour` | `20` | Answers given without a question to one trader in one hour, beyond which events are dropped |
| `TraderAgent:PauseBetweenEventsOnASubject` | `00:15:00` | The same venue, limit or request is not told again to a trader before this time |
| `TraderAgent:ConversationRetention` | `30.00:00:00` | How long a conversation is kept in `desk-state`, 30 days at most |

## Feature flags (OpenFeature with flagd)

Flags live in [`deploy/flagd/flagd.json`](../deploy/flagd/flagd.json), mounted into flagd under Aspire and in Kubernetes. They change at runtime without a redeployment.

| Flag | Default | Effect |
|---|---|---|
| `market-data-venue-<venue>-enabled` | on | Turns a spot and option quote venue off or on (`deribit`, `binance`, `bybit`, `okx`, `coinbase`, `kraken`, `bitstamp`) |
| `instruments-catalog-<venue>-enabled` | on | Excludes a venue from chain reconciliation (`deribit`, `okx`, `bybit`, `binance`) |

## Deployment environments

`deploy/helmfile.yaml.gotmpl` declares five environments; `workstation` layers `workstation.yaml` over `local.yaml`, and `sandbox`, where clients try the [client API](client-api.md#sandbox), layers `sandbox.yaml` over `staging.yaml`: the release of staging on a simulated market, installed by Helmfile itself, with one database instance and no backup.

| Value | local | workstation | staging | production |
|---|---|---|---|---|
| `publicHost` | `pricing.localtest.me` | same | `pricing-staging.example.com` | `pricing.example.com` |
| `imageRegistry` | `pricing` | `pricing-registry:5000/pricing` | `ghcr.io/pricing` | `ghcr.io/pricing` |
| `messagingTransport` | `Nats` | `Nats` | `Nats` | `Nats` |
| `lightweight` | `true` | `true` | `false` | `false` |
| `postgresInstances` | 1 | 1 | 2 | 3 |
| `selfSignedTls` | `true` | `true` | `false` (Let's Encrypt) | `false` (Let's Encrypt) |
| `developmentTraderAccount` | `true` | `true` | `false` | `false` |
| `kyverno` (signed images required) | `false` | `false` | `true` | `true` |
| `meshMutualTls` (Istio ambient) | `false` | `false` | `true` | `true` |
| `chaosExperiments` | `true` | `false` | `true` | `false` |
| `logsAndTraces` | default `true` | `false` | default `true` | default `true` |
| `deliveredByArgoCd` | `false` | `true` | `true` | `true` |
| `gatewayServiceType` | `LoadBalancer` | `NodePort` | `LoadBalancer` | `LoadBalancer` |
| `components.monitoring` | `true` | `false` (on demand) | `true` | `true` |
| `components.databaseBackups` | `false` | `false` | `true` | `true` |

Other environment values: `publicHttpsPort` (443), `clusterIssuer`, `imageTag` and `imageTags` (one tag per service on the workstation), `imagePullPolicy`, `dapr`, `harbor`, `argocd`, `databaseBackups.destinationPath`, `databaseBackups.endpointURL`, `databaseBackups.archiveSuffix`, `databaseBackups.restore`, `databaseBackups.restoreFromArchiveSuffix` (see [running.md](running.md#restore-the-databases-from-their-backups)).

### Desk assistant

`components.traderAgent: true` in an environment file deploys the assistant and lets the cockpit offer it to traders. Off everywhere: it costs tokens on the Azure bill, and the data terms of the Foundry deployment are to be confirmed before the first question. Rendered and checked, never tried on a real deployment.

| Variable | Content |
|---|---|
| `FOUNDRY_RESOURCE` | Name of the Microsoft Foundry resource, which holds the deployments `claude-opus-5-5` and `claude-opus-4-8` |
| `FOUNDRY_CLIENT_ID` | Client id of a managed identity allowed to call that resource; the pod then signs in with it and needs no key |
| `FOUNDRY_CREDENTIALS_SECRET` | Name of a Kubernetes secret holding the key under `api-key`, where there is no Key Vault |

On Azure, without either of the last two, the key is read from the Key Vault of the foundations, under `foundry-api-key`. Models, tokens per trader and day are chart values (`traderAgent.*`). Under Aspire, the assistant is offered once `TraderAgent:FoundryResource` is set, with its key in `TraderAgent:FoundryApiKey` (`dotnet user-secrets`, never a file of the repository). `mise run dev:assistant` offers it over a simulated model instead, with every action open to the settings of the trader; the platform installed in CI does the same, and lets the assistant watch the desk (`simulatedAssistant` of the Helmfile); on the workstation, `mise run platform:assistant on`.

### Infrastructure components

Each `components.<name>` value of an environment file installs or removes a piece of infrastructure: `externalSecrets`, `certManager`, `envoyGateway`, `cloudNativePg`, `monitoring` (default on), `databaseBackups` and `kargo`, which proposes production releases (default off).

### Chart switches (`deploy/helm/pricing-platform`)

Every component has an `enabled` switch and takes its resources from values; disabling a service also removes its database, secrets, migrations, routes and the network policies naming it.

| Value | Effect |
|---|---|
| `services.<service>.enabled` | `instrumentsApi`, `pricingParametersApi`, `positionsApi`, `marketDataFeeder`, `pricingSilo`, `gateway`, `web` |
| `messaging.transport`, `brokers.nats`, `brokers.redpanda` | Transport and the brokers the chart deploys |
| `identity.deployKeycloak`, `identity.keycloakReplicas`, `identity.developmentTraderAccount` | Keycloak and the development accounts |
| `postgres.cloudNativePg.enabled`, `postgres.connectionPooler.enabled`, `postgres.backup`, `postgres.recovery` | Databases, PgBouncer poolers, backups and recovery |
| `orleansMembership.enabled`, `flagd.enabled`, `referenceData.enabled` | Valkey for Orleans, flagd, reconciliation CronJobs |
| `serviceMesh.enabled` | Opens the tunnel port of the mesh and the address of its node probes in the network policies; set by the Helmfile from `meshMutualTls` |
| `autoscalingEngine`, `kedaNamespace` | `Hpa` or `Keda`; the namespace KEDA reads the backlog of the broker from |
| `networkPolicies.enabled`, `smokeTests.enabled`, `observability.enabled`, `gatewayApi.enabled` | Default-deny policies, `helm test`, telemetry, Gateway API routes |

The `lightweight` profile (local and workstation) reduces everything to the minimum: one replica per service, workstation .NET garbage collection in conservative mode (`DOTNET_gcServer=0`, `DOTNET_GCConserveMemory=7`), serial GC for Keycloak, 16 MB of PostgreSQL `shared_buffers`, Prometheus retention of 12 hours, Alertmanager, Dex and Argo CD notifications off.

## Secrets

The chart renders **no secret value**: renders are reproducible and can be compared offline (`platform:verify` renders each environment twice). Passwords are generated once inside the cluster by [External Secrets Operator](https://external-secrets.io), with a `Password` generator and `ExternalSecret` resources in `refreshPolicy: CreatedOnce`.

| Secret | Content |
|---|---|
| `pricing-platform-oidc-clients` | Secrets of the `pricing-gateway` and `pricing-engine` clients, Keycloak admin password |
| `pricing-platform-<database>-db-runtime` | DML role of a database: `username`, `password` and the Npgsql `connection-string`; CloudNativePG reads the role password from it |
| `grafana-admin` | Grafana administrator, created once |
| `pricing-platform-database-backup-credentials` | Object storage credentials of the backups (staging, production) |

The Keycloak realm is a ConfigMap without secrets: Keycloak substitutes `${PRICING_GATEWAY_CLIENT_SECRET}` and `${PRICING_ENGINE_CLIENT_SECRET}` from its environment. Never use `lookup` or `rand*` in a chart: Argo CD and offline renders do not support `lookup`, so every render would rotate passwords.

## Azure foundations

**To set Azure up, follow [Setting up Azure](azure-setup.md)**: where each identifier and key goes, step by step. This part describes the settings.

The `azure-foundations` chart declares the Azure resources of an environment for Azure Service Operator: private endpoints, Event Hubs Premium, PostgreSQL Flexible Server, two Managed Redis (`orleans-clustering`, `desk-state`), Key Vault and the storage account of the market archive. It is off (`azureFoundations: false`) until a subscription exists; it has been rendered and checked against the operator schemas, never applied. The variables below are read from the environment when Helmfile renders; none is a secret, and a missing one stops the render by its name.

| Variable | Content |
|---|---|
| `AZURE_SUBSCRIPTION_ID` | Subscription that holds the resources |
| `AZURE_TENANT_ID` | Entra tenant of the subscription |
| `AZURE_CLIENT_ID` | Client id of the managed identity the operator works with (workload identity, no client secret), created with the cluster |
| `AZURE_LOCATION` | Region with three availability zones, for example `francecentral` |
| `AZURE_NAME_SUFFIX` | 3 to 6 lower case letters or digits: Azure names are unique worldwide |
| `AZURE_CLUSTER_OIDC_ISSUER` | OIDC issuer of the AKS cluster, trusted by the managed identities |

```bash
cd deploy && helmfile --environment staging --state-values-set azureFoundations=true --selector name=azure-foundations template
```

With `azureFoundations: true`, Helmfile also points the platform at these services: Event Hubs as the transport, no NATS, no Valkey in the cluster, and four databases on the managed server. The market history and Keycloak keep their CloudNativePG clusters; the finished market days are archived every night in the container `market-archive` of a storage account without key nor public access, which only the archive job may write.

| Key | Default | Effect |
|---|---|---|
| `postgres.managedServer.host` | `""` | PostgreSQL server outside the cluster; empty keeps every database on CloudNativePG. Services go through its PgBouncer (port 6432), migrations straight to it (5432). Needs `continuousDelivery.argoCd` |
| `postgres.managedServer.databases` | the four databases without hypertables | Databases it holds |
| `postgres.managedServer.administratorSecret` | `""` | Secret (key `password`) of the administrator, used only by the jobs that create the owner and runtime roles (`files/managed-database-roles.sql`) |
| `orleansMembership.connectionSecret`, `deskState.connectionSecret` | `""` | Secret (key `connection-string`) of a Redis outside the cluster; set `enabled: false` with it |

Keys never go through these variables: the operator writes them in the cluster (`azure-event-hubs`, `azure-event-hubs-scaler`, `azure-event-hubs-on-premises-feeders`, `azure-orleans-clustering`, `azure-desk-state`), External Secrets generates the PostgreSQL administrator password once (`azure-postgresql-administrator`), and keys of outside providers are read from Key Vault through the `azure-key-vault` secret store. Resources that hold data carry `reconcile-policy: detach-on-delete`: removing them from git leaves them in Azure.

### Front Door

`azureFrontDoor: true`, next to `azureFoundations: true`, puts Azure Front Door Premium and its firewall before the desk, identity and client hosts and takes the gateway of the cluster off the internet: Envoy gets an internal load balancer behind a Private Link Service, on its own subnet. Rendered and checked, never applied.

| Key (`azure-foundations`) | Default | Effect |
|---|---|---|
| `frontDoor.hosts` | from `publicHost` in Helmfile | Hosts served, each with a certificate Azure manages; an empty list is refused |
| `frontDoor.firewallMode` | `Prevention` | `Detection` logs what the firewall would block without blocking it |
| `frontDoor.requestsPerMinutePerAddress` | `6000` | Requests of one address beyond which it is blocked; a trading floor often shares one address |

Three steps stay manual on the first deployment:

1. Approve the connection of Front Door on the Private Link Service. The service accepts requests from any subscription, since Front Door connects from one Microsoft owns, and approves none by itself.
2. Create, for each host, the DNS record that proves its ownership (`_dnsauth.<host>`) and the one that points it to the Front Door endpoint.
3. Give the gateway a certificate from a public authority (`clusterIssuer`): Front Door checks its name and refuses a self-signed one. The issuer must prove the domain through DNS, since nothing reaches the cluster over HTTP any more.

Private Link origins exist only in some regions, those with availability zones: check `AZURE_LOCATION` against [the list of Microsoft](https://learn.microsoft.com/en-us/azure/frontdoor/private-link). Routes are never cached, because [Front Door refuses WebSockets on a cached route](https://learn.microsoft.com/en-us/azure/frontdoor/standard-premium/websocket); it also closes a WebSocket idle for five minutes and may cut one after two hours, so the desk reconnects.

### Azure monitoring

`azureMonitoring: true`, next to `azureFoundations: true`, keeps the telemetry in Azure Monitor (chart `azure-monitoring`). Rendered and checked, never applied.

- **Metrics**: Prometheus stays in the cluster, evaluates the alert rules and feeds Grafana as elsewhere, and [writes every sample to an Azure Monitor workspace](https://learn.microsoft.com/en-us/azure/azure-monitor/metrics/prometheus-remote-write) with its own managed identity, which may only publish.
- **Traces and logs**: the collectors send them to Application Insights, backed by a Log Analytics workspace; Loki and Tempo are not installed, so Grafana shows metrics only and traces are read in the Azure portal.

| Variable or key | Content |
|---|---|
| `AZURE_METRICS_INGESTION_URL` | Where Prometheus writes: `<endpoint>/dataCollectionRules/<immutable-id>/streams/Microsoft-PrometheusMetrics/api/v1/write?api-version=2023-04-24` |
| `AZURE_METRICS_WRITER_CLIENT_ID` | Client id of the managed identity Prometheus writes with |
| `logRetentionDays`, `dailyLogQuotaGB` | 30 days, 5 GB a day; Azure drops the logs of the day beyond the quota |

Both variables exist only once Azure has created the resources, so the first deployment runs without them and Prometheus writes nothing to Azure. The operator then publishes their values in the `monitoring` namespace: `azure-metrics-endpoint` (`endpoint`), `azure-metrics-rule` (`immutable-id`) and `azure-metrics-writer` (`client-id`). Set both and deploy again; one without the other stops the render.

### Sign-in with Entra ID

`entraId: true`, next to `azureFoundations: true`, replaces Keycloak: traders sign in with the company tenant and clients with an Entra External ID tenant of their own. Keycloak, its database and the `identity.` host are no longer deployed. Rendered and checked, never tried on a real tenant.

| Variable | Content |
|---|---|
| `AZURE_TENANT_ID` | Company tenant, where the traders and the services are |
| `ENTRA_DESK_APPLICATION_ID` | Application the gateway signs traders in with; it is also the API the tokens are for |
| `ENTRA_PRICING_ENGINE_APPLICATION_ID` | Application of the pricing engine, which reads the APIs as itself |
| `ENTRA_QUOTING_BACKTESTER_APPLICATION_ID` | Application of the backtester, which reads the recorded market and requests, the listed chains and the pricing parameters as itself: grant it the app roles `market-history.read`, `request-history.read`, `instruments.read` and `pricing-parameters.read` |
| `ENTRA_TOKEN_LEDGER_APPLICATION_ID` | Application of the token ledger, which reads the delivery prices of expired options as itself: grant it the app role `positions.read` |
| `ENTRA_CLIENTS_TENANT_ID`, `ENTRA_CLIENTS_TENANT_NAME` | Tenant of the clients: its id, and the name before `.ciamlogin.com` |
| `ENTRA_CLIENTS_APPLICATION_ID` | Application the client site signs clients in with |
| `ENTRA_CLIENTS_ISSUER` | The `issuer` given by `https://<name>.ciamlogin.com/<tenant id>/v2.0/.well-known/openid-configuration`, copied as it is |

The four `ENTRA_CLIENTS_*` variables are needed only with the client site (`components.clientSite`).

What to declare in Entra ID:

1. **Desk application**: access tokens of version 2, the application ID URI `api://<application id>`, the redirect address `https://<public host>/signin-oidc`, and the app roles `client` and `trader` for users. It exposes the scopes `instruments.read`, `instruments.write`, `instruments.import`, `pricing-parameters.read`, `pricing-parameters.write`, `positions.read`, `request-history.read`, `request-history.read-own`, `market-history.read`, `trader-agent.ask`, `market-news.read`, `token-ledger.read`, `token-ledger.read-own`, `token-ledger.move` and `backtests.run`: a scope missing there refuses every sign-in.
2. **Pricing engine application**: the desk application also declares, as app roles for applications, the API permissions the engine needs (`instruments.read`, `pricing-parameters.read`, `market-history.read`, `market-news.read`, `positions.read`), granted to the engine by an administrator. The **backtester application** is granted `market-history.read`, `request-history.read`, `instruments.read` and `pricing-parameters.read`.
3. **Clients application**, in the clients tenant: the same kind of application on the client host, with the app role `client` and the scopes `instruments.read`, `pricing-parameters.read`, `request-history.read-own` and `token-ledger.read-own` only.
4. **Secrets**, in the Key Vault of the foundations: `entra-desk-client-secret`, `entra-pricing-engine-client-secret`, `entra-quoting-backtester-client-secret`, `entra-clients-client-secret`. External Secrets copies them to the cluster every hour; restart the service after replacing one. The vault answers only inside the private network.

Feeders that share their feeds need an application too: `identity.entra.marketDataFeeder.applicationId`, with its secret in `entra-market-data-feeder-client-secret`.

## Azure cluster

The `azure-cluster` chart declares what must exist before the platform: resource group, network, AKS cluster (Cluster API Provider Azure, Cilium, three zones, workload identity) and the identity of the operator that then creates the foundations from inside AKS. It is applied from a management cluster with the Azure provider installed (`clusterctl init --infrastructure azure`) and an `aso-credential` Secret in `pricing-clusters`. It has been checked against the provider schemas, never applied.

| Variable | Content |
|---|---|
| `AZURE_LOCATION`, `AZURE_NAME_SUFFIX` | As for the foundations, with the same values |
| `AZURE_KUBERNETES_VERSION` | A version AKS offers in the region (`az aks get-versions --location <region>`), written `v1.x.y` |
| `AZURE_API_SERVER_AUTHORIZED_RANGES` | Address ranges that may reach the API server, separated by commas, the management cluster among them; an empty list and `0.0.0.0/0` are refused |
| `AZURE_ADMINISTRATORS_GROUP_ID` | Entra group of the cluster administrators, optional |

```bash
helmfile --file deploy/azure-cluster.helmfile.yaml.gotmpl --environment staging template
```

Once the cluster runs, two variables of the foundations are read in the management cluster, in the ConfigMaps `<name>-oidc-issuer` (`issuer`, for `AZURE_CLUSTER_OIDC_ISSUER`) and `<name>-platform-operator` (`client-id`, for `AZURE_CLIENT_ID`).

### Feeders on premises

`azurePremisesLink: true` keeps the market data feeders next to the venues: Azure runs no feeder, and the `azure-cluster` chart opens a VPN gateway (two active instances) and a DNS resolver that gives the premises the private address of Event Hubs. Rendered and checked, never applied.

Set the flag on both deployments (`--state-values-set azurePremisesLink=true`), then:

1. Read the two addresses of the gateway in the ConfigMap `<name>-premises-link` of the management cluster (`first-address`, `second-address`) and configure the VPN device of the premises with them.
2. Declare the premises. The Azure operator offers neither of these two resources, so this is the one step outside git:

   ```bash
   az network local-gateway create --resource-group "$NAME" --name premises \
     --gateway-ip-address "$PREMISES_PUBLIC_ADDRESS" --local-address-prefixes "$PREMISES_ADDRESS_RANGE"
   az network vpn-connection create --resource-group "$NAME" --name premises \
     --vnet-gateway1 "$NAME-premises" --local-gateway2 premises --shared-key "$PREMISES_VPN_SHARED_KEY"
   ```

   `NAME` is `pricing-<environment, 5 letters>-<AZURE_NAME_SUFFIX>`. The range of the premises must not overlap `10.40.0.0/16`, `10.41.0.0/16` nor `10.244.0.0/16`.
3. On the DNS server of the premises, forward `servicebus.windows.net` to `10.40.67.4` (`premisesLink.dnsResolverAddress`).
4. Copy the Secret `azure-event-hubs-on-premises-feeders`, written by the operator in the `pricing` namespace of AKS, to the `pricing` namespace of the cluster on premises. Its key may send and never read.
5. Install the feeders there, with the same `AZURE_NAME_SUFFIX`:

   ```bash
   helmfile --file deploy/premises.helmfile.yaml.gotmpl --environment staging apply
   ```

`PREMISES_OTLP_HOST` names the collector that receives their telemetry, by default the one of the platform in the `monitoring` namespace.

The feeders need nothing else from Azure: each one relays every configured underlying (`sharing.enabled: false`), so they read neither the instruments nor the feed claims.

## Autoscaling

| Key | Default | Effect |
|---|---|---|
| `messaging.eventHubs.scalerCredentialsSecret` | `""` | Secret (keys `sasl`, `username`, `password`, `tls`; in Azure produced by External Secrets from Key Vault with `username` `$ConnectionString`) that lets KEDA read the consumer group lag of an event hub; empty keeps Event Hubs services on the processor trigger only |
