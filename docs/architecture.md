# Architecture

## System context

```mermaid
flowchart TB
    trader([Trader<br/>roles trader])
    client([Client<br/>role client])
    venues[[Public venues<br/>Deribit · Binance · Bybit · OKX<br/>Coinbase · Kraken · Bitstamp]]
    fred[[FRED<br/>3-month Treasury bill]]
    keycloak[[Keycloak<br/>OIDC identity provider]]
    platform[Pricing platform]

    trader -- desk in the browser --> platform
    client -- desk in the browser --> platform
    platform -- WebSocket ticks, REST listings --> venues
    platform -- risk-free rate --> fred
    platform -- sign-in, tokens, roles --> keycloak
```

The platform never trades on the venues: it reads their public market data, values the listed options, streams theoretical values and executable prices to traders and clients, and books the trades its clients make with the desk.

## Containers

```mermaid
flowchart LR
    subgraph Browser
        desk[Desk<br/>React · SignalR MessagePack]
    end

    subgraph Edge
        gw[Gateway<br/>BFF cookie session · YARP · SignalR hubs]
    end

    subgraph Services
        ins[Instruments.Api<br/>REST · gRPC · outbox]
        par[PricingParameters.Api<br/>REST · gRPC · outbox]
        pos[Positions.Api<br/>REST · competing consumer]
        feed[MarketData.Feeder<br/>A/B feeds]
        silo[Pricing.Silo<br/>Orleans: pricing and quoting grains]
    end

    subgraph Infrastructure
        bus[(Message bus<br/>NATS JetStream · Redpanda · Dapr)]
        pgi[(PostgreSQL<br/>instruments)]
        pgp[(PostgreSQL<br/>pricing_parameters)]
        pgo[(PostgreSQL<br/>positions)]
        valkey[(Valkey<br/>Orleans membership · quoting state<br/>session keys · favourites)]
        flagd[flagd<br/>feature flags]
        kc[Keycloak]
    end

    desk -- HTTPS cookie + X-CSRF --> gw
    desk -- WebSocket /hubs/option-chains --> gw
    desk -- WebSocket /hubs/quote-requests --> gw
    gw -- REST with the user token --> ins & par & pos
    gw -- Orleans client streaming --> silo
    gw --- valkey
    gw -- OIDC code flow --> kc
    silo -- gRPC, client credentials --> ins & par
    silo --- valkey
    feed -- venue-spot-ticks, option-chain-quotes --> bus
    ins -- option-chain-listed, option-chain-revised --> bus
    par -- underlying-parameters-changed --> bus
    bus --> silo
    silo -- trades-executed --> bus
    bus --> pos
    ins --- pgi
    par --- pgp
    pos --- pgo
    feed & ins --- flagd
```

| Container | Host project | Responsibility |
|---|---|---|
| Instruments | `Instruments.Api` | Listed option chains consolidated from Deribit, OKX, Bybit and Binance; venue listings (symbol, premium currency, multiplier, minimum quantity, tick size schedule); reconciliation and delisting; REST and gRPC reads |
| Pricing parameters | `PricingParameters.Api` | Versioned volatility, risk-free rate and dividend yield per underlying; calibration from the Deribit DVOL index, 30-day realised volatility and FRED |
| Market data | `MarketData.Feeder` | Venue spot ticks and option chain quotes over WebSocket (REST polling as fallback), conflated and published only when they change |
| Pricing | `Pricing.Silo` | `UnderlyingGrain` arbitrates the A/B feeds and computes the composite spot; `OptionChainGrain` revalues a whole chain, fits the smile and streams theoretical values |
| Quoting | `Pricing.Silo` (hosted) | `QuoteStreamGrain` streams executable two-way prices for a request, applies last look and publishes trades; `QuoteBlotterGrain` serves the trader blotter and the desk halt |
| Positions | `Positions.Api` | Books every executed trade exactly once into desk positions; REST reads |
| Gateway | `Gateway` | OIDC session in a `__Host-` cookie, YARP to the APIs with the user token, SignalR hubs for chains and requests for stream, per-trader rate limits, favourites, web vitals |
| Desk | `web` | Trading desk: option chains, smile, inspector, requests for stream, blotter, positions, markets, referential |

## Bounded contexts and clean architecture

Each bounded context is split into layers whose dependencies point inwards only; `tests/Architecture.Tests` fails the build otherwise.

```mermaid
flowchart LR
    host[Host<br/>Api · Silo · Feeder<br/>composition root]
    adapters[Adapters<br/>EF Core · messaging · gRPC · HTTP · venues]
    usecases[UseCases<br/>application rules and ports]
    entities[Entities<br/>business rules, no dependency]
    contracts[Contracts<br/>integration events · topics · protos · grain interfaces]

    host --> adapters --> usecases --> entities
    host --> contracts
    adapters --> contracts
```

| Rule | Enforced by |
|---|---|
| `Entities` depend on nothing, `UseCases` only on `Entities` | `CleanArchitectureRulesTests` |
| A context reaches another context only through its `Contracts` | `CleanArchitectureRulesTests` |
| No project, namespace or type named `Core`, `Domain`, `Common`, `Shared`, `Helpers`, `Utils`, `Manager` | `NamingConventionsTests` |
| No `System.Threading.Lock`; every type holding a lock or a concurrent collection is explored by a Coyote scenario | `ConcurrencyRulesTests` |
| Time is read through `TimeProvider`, never `DateTime.UtcNow`, `Stopwatch`, `Task.Delay` without a provider, `Thread.Sleep` | `src/BannedSymbols.txt` (RS0030, a build error) |

## Communication styles

| Need | Style | Where |
|---|---|---|
| State propagation between contexts | Message bus through the `Messaging` abstraction; outbox for events born in a database transaction | Instruments, PricingParameters, Quoting |
| Hot path of pricing | Orleans calls and `IAsyncEnumerable` streaming grain calls | Gateway → `OptionChainGrain`, `QuoteStreamGrain` |
| Synchronous internal reads | gRPC (`Protos/` in Contracts, linted by buf), client-side round robin over `dns:///` addresses | Silo → Instruments, PricingParameters |
| External and desk calls | REST with OpenAPI 3.1 generated at build into `api/`, linted by Spectral | Gateway → APIs |
| Trader stream | SignalR with MessagePack: snapshot, then deltas computed per trader with display-precision tolerance, periodic snapshot refresh, sequence gap detection | Gateway → desk |

## Message topics

| Topic | Guarantee | Producer | Consumers |
|---|---|---|---|
| `market-data.venue-spot-ticks` | Latest value only | Feeder (every replica) | Silo (`VenueSpotTickHandler` → `UnderlyingGrain`) |
| `market-data.option-chain-quotes` | Latest value only | Feeder (every replica) | Silo (`OptionChainQuotesTickHandler` → `UnderlyingGrain` → `OptionChainGrain`) |
| `instruments.option-chain-listed` | Durable | Instruments (outbox) | — (audit, future consumers) |
| `instruments.option-chain-revised` | Durable | Instruments (outbox) | Silo (`OptionChainRevisedHandler`: chains reload their composition) |
| `pricing-parameters.underlying-parameters-changed` | Durable | PricingParameters (outbox) | Silo (`UnderlyingPricingParametersChangedHandler`) |
| `quoting.trades-executed` | Durable, idempotent by trade id | Quoting (grain state written first, then published) | Positions (competing consumer, booked exactly once) |

### Transports

The transport is chosen with `Messaging:Transport`; application code only knows `IMessagePublisher` and `IMessageHandler<T>`. Every transport passes the same contract suite (`tests/Messaging.ContractTests/MessageTransportContract.cs`) against real brokers.

| Mode | NATS | Redpanda | Dapr |
|---|---|---|---|
| Latest value only | Core pub/sub, queue group when competing | Compacted topic | Component semantics |
| Durable, competing | JetStream durable pull consumer | Consumer group, offset committed on acknowledgement | Component `messaging`, `consumerGroup={appID}` |
| Durable, broadcast | JetStream ordered consumer | One group per instance | Component `messaging-broadcast`, `consumerGroup={uuid}` |

Handlers are idempotent (at-least-once delivery): they compare versions, sequences or venue timestamps and never assume exactly-once.

## Orleans grains

| Grain | Key | State | Role |
|---|---|---|---|
| `UnderlyingGrain` | Underlying symbol | In memory, rebuilt from the feeds | Keeps the newest tick per venue and per option venue symbol (A/B arbitration by venue timestamp), computes the composite spot (median of fresh venues), forwards spot and venue chain quotes to the chains it follows, describes venue health |
| `OptionChainGrain` | Underlying and expiry | In memory, rebuilt from the underlying, the parameters and the listing | Reentrant; marks the chain changed on every input and revalues it at most once per `Pricing:RevaluationInterval` while it has watchers: implied volatilities, market carry, smile, theoretical values and greeks, published as one columnar update |
| `DeskVolatilityMarksGrain` | Underlying | Valkey (`desk` storage) | The desk volatility marks of every expiry of an underlying; a chain reads its marks at activation and is told of every change, then revalues its desk fair price |
| `QuoteStreamGrain` | Request id | Valkey (`quoting` storage) | One request for stream: automatic or manual pricing around the theoretical value, last look, trade, durable decisions, legs published after being written |
| `QuoteBlotterGrain` | Desk | Valkey | The blotter of the trader, risk limits and the desk halt |

## Flows

### From a venue tick to the desk

```mermaid
sequenceDiagram
    autonumber
    participant V as Venue WebSocket
    participant F as Feeder (A and B)
    participant B as Bus
    participant U as UnderlyingGrain
    participant C as OptionChainGrain
    participant G as Gateway
    participant D as Desk

    V->>F: ticker / trade (venue timestamp)
    F->>F: OptionQuoteBook / VenueSpotBook keep the latest per instrument
    F->>B: every 100 ms (spot) or 250 ms (option chains), only what changed
    B->>U: venue-spot-ticks, option-chain-quotes (from both feeders)
    U->>U: keep the newest per venue by venue timestamp, drop duplicates
    U->>C: composite spot, venue chain quotes (one-way, ignore older)
    C->>C: mark changed, timer revalues at most every 250 ms
    C-->>G: IAsyncEnumerable of columnar updates (latest value only)
    G->>G: OptionChainFeed shares one upstream per chain across traders
    G-->>D: snapshot, then deltas of what each trader would see change
```

### Request for stream, trade and booking

```mermaid
sequenceDiagram
    autonumber
    participant Cl as Client desk
    participant G as Gateway QuoteRequestHub
    participant Q as QuoteStreamGrain
    participant C as OptionChainGrain
    participant V as Valkey
    participant B as Bus
    participant P as Positions.Api
    participant T as Trader blotter

    Cl->>G: RequestStream(option, quantity)
    G->>Q: open (desk limits, halt, client identity)
    Q->>C: follow theoretical values
    loop every Quoting:RefreshInterval
        C-->>Q: theoretical value, screen, tick size
        Q->>V: persist a new quote version only when the price changes
        Q-->>Cl: executable bid and ask, version, validity
        Q-->>T: blotter view
    end
    Cl->>G: Accept(version, side, price seen)
    G->>Q: last look: validity, version, price no worse for the client
    Q->>V: write the trade and its legs
    Q->>B: TradeExecuted per leg (message id = trade id)
    B->>P: competing consumer
    P->>P: book once per trade id (optimistic version, retries)
```

### Reference data reconciliation

```mermaid
sequenceDiagram
    autonumber
    participant J as CronJob or desk Synchronize
    participant I as Instruments.Api
    participant Ven as Venue catalogs
    participant DB as PostgreSQL
    participant B as Bus
    participant C as OptionChainGrain

    J->>I: POST /v1/option-chains/reconciliations
    I->>Ven: Deribit, OKX, Bybit, Binance (feature-flagged)
    I->>I: list new chains and strikes, revise listings, delist what a venue stopped trading (never on a venue outage)
    I->>DB: one transaction with the outbox rows
    I->>B: OptionChainRevised (outbox dispatcher, every pod, SKIP LOCKED)
    B->>C: reload the composition, traders get a new snapshot
```

## Every replica active

No component relies on leader election, active/standby or sticky sessions.

| Component | How several replicas stay correct |
|---|---|
| Feeder | Every replica publishes the raw venue ticks with the venue timestamp; `UnderlyingGrain` keeps the newest per venue or option venue symbol, so two feeders give exactly the spot of one and losing one leaves no gap |
| Gateway | The session lives in the cookie, encrypted by a key ring shared in Valkey; the desk opens SignalR WebSockets without negotiation, so any gateway serves any request |
| APIs | The outbox is dispatched by every pod (`FOR UPDATE SKIP LOCKED`); a resend already stored by the broker is a success; a concurrent listing on two pods answers 201 and 409 |
| Positions | Competing consumer, idempotent by trade id, optimistic versioning |
| Silo | Orleans places each grain once in the cluster; grain state that must survive is in Valkey |

Proven by `Gateway.IntegrationTests` (two gateways on one Valkey), `TwoApiPodsTests` (two APIs on one database and broker), `Pricing.Grains.Tests` (two interleaved feeders, silo failure) and the transport contract (resend of a durable message).

## Data stores

| Store | Owner | Content |
|---|---|---|
| PostgreSQL, schema `instruments` | Instruments | Option contracts, venue listings, outbox |
| PostgreSQL, schema `pricing_parameters` | PricingParameters | Versioned parameters, outbox |
| PostgreSQL, schema `positions` | Positions | Positions, booked trade ids |
| Valkey | Silo | Orleans membership, `quoting` grain storage (AOF) |
| Valkey | Gateway | Data Protection key ring, favourite chains per trader |

Each service owns its database and schema; nothing lives in `public`. Migrations run once per release with the owner role (Helm hook or Argo CD job); pods use a DML-only role.

## Deployment topology

```mermaid
flowchart TB
    subgraph Mac[Workstation]
        subgraph VM[Podman machine pricing · 8 vCPU · 12 GB]
            reg[(pricing-registry<br/>OCI images and the deployment artifact)]
            subgraph K8s[Cluster API workload cluster · Kubernetes 1.37]
                cp[control plane]
                wk[worker]
                subgraph ns[namespaces]
                    argocd[argocd<br/>one Application per Helmfile release]
                    pricing[pricing<br/>services, PostgreSQL clusters, Keycloak, NATS, Valkey, flagd]
                    cnpg[cnpg-system<br/>CloudNativePG operator, Barman plugin]
                    gwns[envoy-gateway-system]
                    infra[cert-manager · external-secrets · capi-system · capd-system]
                    mon[monitoring<br/>on demand]
                end
            end
        end
        proxy[pricing-gateway-proxy<br/>127.0.0.1:8443]
    end

    reg -- images, artifact --> argocd
    argocd --> pricing & cnpg & gwns & infra & mon
    proxy --> gwns
```

The same Helmfile (`deploy/helmfile.yaml.gotmpl`) describes `local`, `workstation`, `staging` and `production`. On the workstation, Helmfile pre-renders every release (`eng/renderDeploymentCommand.ts`), the manifests are pushed as an OCI artifact, and Argo CD applies one application per release. Remote environments are delivered by an Argo CD `ApplicationSet` over the same Helmfile. Details: [running.md](running.md) and [configuration.md](configuration.md).

## Concurrency model

| Where | Model |
|---|---|
| Grains | Single-threaded turns; `OptionChainGrain` is reentrant and mutates state only synchronously between awaits |
| Feeder books (`OptionQuoteBook`, `VenueSpotBook`) | `lock (object)` around in-memory books shared by venue readers and the relay |
| Gateway feeds (`OptionChainFeeds`, `OptionChainFeed`) | One upstream grain stream per chain shared by every trader; readers wait on their own completion source |
| Messaging (`TopicProvisioningCache`) | Concurrent dictionary of lazy provisioning tasks |

Every one of these types is named by a Coyote scenario (`[ExploresConcurrencyOf]`) and explored systematically in strict mode: an uncontrolled call or an exploration without a path fails the test. See [quality.md](quality.md).
