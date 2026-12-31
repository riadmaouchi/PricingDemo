# Architecture

Every diagram uses the same colours: amber for people, blue for what runs in the browser, violet for the edge, green for services, rose for the pricing engine, slate for data and orange for systems outside the platform.

## System context

```mermaid
%%{init: {"theme": "base", "themeVariables": {"fontFamily": "Inter, Segoe UI, sans-serif", "fontSize": "15px", "lineColor": "#64748b", "edgeLabelBackground": "#ffffff", "clusterBkg": "#f8fafc"}}}%%
flowchart LR
    trader(["👩‍💼 Trader<br/><small>role trader</small>"]):::person
    client(["🧑‍💻 Client<br/><small>role client</small>"]):::person
    agent(["🤖 AI assistant<br/><small>MCP client, read only</small>"]):::person

    subgraph platform["🏛️ Pricing platform"]
        direction TB
        cockpit["🖥️ Trader cockpit<br/><small>desk.&lt;host&gt;</small>"]:::front
        site["🌐 Client site<br/><small>client.&lt;host&gt;</small>"]:::front
        engine{{"⚙️ Pricing and quoting engine"}}:::engine
        cockpit --> engine
        site --> engine
    end

    venues[["🏦 Public venues<br/><small>Deribit · Binance · Bybit · OKX<br/>Coinbase · Kraken · Bitstamp</small>"]]:::external
    fred[["📈 FRED<br/><small>3-month Treasury bill</small>"]]:::external
    idp[["🔐 Identity provider<br/><small>Keycloak · Entra ID in Azure</small>"]]:::external

    trader == "chains, blotter, positions,<br/>pricing sheets, marks" ==> cockpit
    client == "chains, requests for stream,<br/>own trades" ==> site
    agent -. "MCP over HTTPS" .-> cockpit
    engine -- "WebSocket ticks, REST listings" --> venues
    engine -- "risk-free rate" --> fred
    platform -- "sign-in, tokens, desk roles" --> idp

    classDef person fill:#fef3c7,stroke:#b45309,stroke-width:2px,color:#1f2937
    classDef front fill:#dbeafe,stroke:#2563eb,stroke-width:2px,color:#0f172a
    classDef engine fill:#ffe4e6,stroke:#e11d48,stroke-width:2px,color:#0f172a
    classDef external fill:#fff7ed,stroke:#ea580c,stroke-width:2px,stroke-dasharray:5 3,color:#1f2937
    style platform fill:#f8fafc,stroke:#94a3b8,stroke-width:1px,color:#0f172a
```

The platform never trades on the venues: it reads their public market data, values the listed options, streams theoretical values and executable prices, and books the trades clients make with the desk. Traders and clients come through two front doors ([decision 0030](decisions/0030-client-site-and-trader-cockpit.md)): the cockpit, where traders see everything the desk knows, and the client site, which shows only what a client may see.

## Two front doors

```mermaid
%%{init: {"theme": "base", "themeVariables": {"fontFamily": "Inter, Segoe UI, sans-serif", "fontSize": "14px", "lineColor": "#64748b", "edgeLabelBackground": "#ffffff", "clusterBkg": "#f8fafc"}}}%%
flowchart LR
    subgraph browser["Browser"]
        direction TB
        cockpitApp["🖥️ <b>Cockpit</b> · index.html<br/><small>chains · smile · inspector · blotter<br/>positions · pricing sheets · parameters and marks</small>"]:::front
        siteApp["🌐 <b>Client site</b> · client.html<br/><small>chains · requests for stream · my trades<br/>markets · referential</small>"]:::front
    end

    subgraph edge["Edge"]
        direction TB
        envoy{{"🚦 Envoy Gateway<br/><small>TLS · one route per host</small>"}}:::edge
        web["📦 web image<br/><small>nginx serves the page<br/>of the host</small>"]:::edge
    end

    subgraph gateways["Gateways: one image, two audiences"]
        direction TB
        gwc["🛡️ <b>gateway</b><br/><small>Gateway:Audience = Cockpit<br/>OptionChainHub · QuoteRequestHub<br/>/mcp · /bff/pricing-sheets · every API route</small>"]:::edge
        gwl["🛡️ <b>gateway-client</b><br/><small>Gateway:Audience = Client<br/>ClientOptionChainHub · ClientQuoteRequestHub<br/>own request history only</small>"]:::edge
    end

    engine{{"⚙️ Orleans silo<br/><small>chains · requests for stream · blotter</small>"}}:::engine

    cockpitApp -- "desk.&lt;host&gt;" --> envoy
    siteApp -- "client.&lt;host&gt;" --> envoy
    envoy -- "/ assets" --> web
    envoy -- "/api · /hubs · /bff · /mcp" --> gwc
    envoy -- "/api · /hubs · /bff" --> gwl
    gwc == "desk fair, marks, venue quotes,<br/>pricing trace, blotter" ==> engine
    gwl == "theoretical values, executable prices<br/>(desk pricing and venue quotes masked)" ==> engine

    classDef front fill:#dbeafe,stroke:#2563eb,stroke-width:2px,color:#0f172a
    classDef edge fill:#ede9fe,stroke:#7c3aed,stroke-width:2px,color:#0f172a
    classDef engine fill:#ffe4e6,stroke:#e11d48,stroke-width:2px,color:#0f172a
    style browser fill:#eff6ff,stroke:#93c5fd,color:#0f172a
    style edge fill:#f5f3ff,stroke:#c4b5fd,color:#0f172a
    style gateways fill:#f5f3ff,stroke:#c4b5fd,color:#0f172a
```

| | Cockpit | Client site |
|---|---|---|
| Host | `desk.<host>` (the public host) | `client.<host>` |
| Page | `index.html`, `web/apps/cockpit` | `client.html`, `web/apps/client` |
| Code | its own workspace, and the shared `web/packages/desk-kit` | its own workspace, and the shared `web/packages/desk-kit`; Biome refuses an import of the cockpit |
| Gateway | `gateway`, audience `Cockpit`, OIDC client `pricing-gateway` | `gateway-client`, audience `Client`, OIDC client `pricing-client-site` |
| What it never sends | — | Desk fair price and volatility, pricing trace, decisions and authors of the desk, venue quotes without a redistribution licence (`ClientSite:ShowsVenueQuotes`) |
| Proof | `DeskAudience` tests, desk wire types | `bundle:client-leaks` refuses cockpit code in the client bundle |

## Containers

Two views of the same containers: how a request travels from the browser, and how state travels between contexts on the bus.

### Request path

```mermaid
%%{init: {"theme": "base", "themeVariables": {"fontFamily": "Inter, Segoe UI, sans-serif", "fontSize": "14px", "lineColor": "#64748b", "edgeLabelBackground": "#ffffff", "clusterBkg": "#f8fafc"}}}%%
flowchart LR
    subgraph browser["Browser"]
        direction TB
        cockpit["🖥️ Cockpit"]:::front
        site["🌐 Client site"]:::front
    end

    subgraph edge["Edge · BFF cookie session"]
        direction TB
        gw["🛡️ gateway<br/><small>audience Cockpit<br/>hubs · YARP · MCP</small>"]:::edge
        gwl["🛡️ gateway-client<br/><small>audience Client<br/>client hubs</small>"]:::edge
    end

    subgraph hot["Hot path · Orleans"]
        silo{{"⚙️ Pricing.Silo<br/><small>chains · requests for stream<br/>blotter · desk marks</small>"}}:::engine
    end

    subgraph reads["Reads · REST and gRPC"]
        direction TB
        ins["📚 Instruments"]:::service
        par["🎛️ PricingParameters"]:::service
        pos["📒 Positions"]:::service
        his["🗂️ RequestHistory"]:::service
    end

    desk[("💾 Valkey desk-state<br/><small>sessions · favourites<br/>pricing sheets · grain state</small>")]:::data

    cockpit == "WebSockets + cookie" ==> gw
    site == "WebSockets + cookie" ==> gwl
    gw == "streaming grain calls" ==> silo
    gwl == "streaming grain calls" ==> silo
    gw -- "REST, user token" --> reads
    gwl -. "own requests only" .-> his
    silo -- "gRPC" --> ins
    silo -- "gRPC" --> par
    gw & gwl & silo --- desk

    classDef front fill:#dbeafe,stroke:#2563eb,stroke-width:2px,color:#0f172a
    classDef edge fill:#ede9fe,stroke:#7c3aed,stroke-width:2px,color:#0f172a
    classDef service fill:#dcfce7,stroke:#16a34a,stroke-width:2px,color:#0f172a
    classDef engine fill:#ffe4e6,stroke:#e11d48,stroke-width:2px,color:#0f172a
    classDef data fill:#f1f5f9,stroke:#475569,stroke-width:2px,color:#0f172a
    style browser fill:#eff6ff,stroke:#93c5fd,color:#0f172a
    style edge fill:#f5f3ff,stroke:#c4b5fd,color:#0f172a
    style hot fill:#fff1f2,stroke:#fda4af,color:#0f172a
    style reads fill:#f0fdf4,stroke:#86efac,color:#0f172a
```

### Event backbone

```mermaid
%%{init: {"theme": "base", "themeVariables": {"fontFamily": "Inter, Segoe UI, sans-serif", "fontSize": "14px", "lineColor": "#64748b", "edgeLabelBackground": "#ffffff", "clusterBkg": "#f8fafc"}}}%%
flowchart LR
    venues[["🏦 Venues"]]:::external
    feed["📡 MarketData.Feeder<br/><small>feeder pairs · A/B</small>"]:::service
    ins["📚 Instruments<br/><small>outbox</small>"]:::service
    par["🎛️ PricingParameters<br/><small>outbox</small>"]:::service

    bus[("📨 Message bus<br/><small>NATS · Redpanda · Dapr · Event Hubs · RabbitMQ</small>")]:::data

    silo{{"⚙️ Pricing.Silo"}}:::engine
    pos["📒 Positions<br/><small>competing · idempotent</small>"]:::service
    his["🗂️ RequestHistory<br/><small>archive</small>"]:::service

    venues == "WebSocket ticks" ==> feed
    feed -- "venue-spot-ticks<br/>venue-traded-volume<br/>option-chain-quotes<br/><i>latest value</i>" --> bus
    ins -- "option-chain-revised<br/><i>durable</i>" --> bus
    par -- "underlying-parameters-changed<br/><i>durable</i>" --> bus
    bus ==> silo
    silo -- "trades-executed<br/>requests-settled<br/><i>durable</i>" --> bus
    bus ==> pos
    bus ==> his

    classDef service fill:#dcfce7,stroke:#16a34a,stroke-width:2px,color:#0f172a
    classDef engine fill:#ffe4e6,stroke:#e11d48,stroke-width:2px,color:#0f172a
    classDef data fill:#f1f5f9,stroke:#475569,stroke-width:2px,color:#0f172a
    classDef external fill:#fff7ed,stroke:#ea580c,stroke-width:2px,stroke-dasharray:5 3,color:#1f2937
```

| Container | Host project | Responsibility |
|---|---|---|
| Instruments | `Instruments.Api` | Listed option chains consolidated from Deribit, OKX, Bybit and Binance; venue listings (symbol, premium currency, multiplier, minimum quantity, tick size schedule); reconciliation and delisting; REST and gRPC reads |
| Pricing parameters | `PricingParameters.Api` | Versioned volatility, risk-free rate and dividend yield per underlying; calibration from the Deribit DVOL index, 30-day realised volatility and FRED; forced parameters with their author |
| Market data | `MarketData.Feeder` | Venue spot ticks and option chain quotes over WebSocket (REST polling as fallback), conflated and published only when they change; feeder pairs share the instrument feeds through claims in Valkey |
| Pricing | `Pricing.Silo` | `UnderlyingGrain` arbitrates the A/B feeds and computes the composite spot; `OptionChainGrain` revalues a whole chain, fits the smile and streams theoretical values |
| Quoting | `Pricing.Silo` (hosted, or on silos of its own: [decision 0099](decisions/0099-quoting-may-have-its-own-silos.md)) | `QuoteStreamGrain` streams executable two-way prices for a request, applies last look and publishes trades; `QuoteBlotterGrain` serves the trader blotter, the risk limits and the desk halt |
| Backtests | `Quoting.Backtester` | Replays one hedge, or the traded requests of a day, under several settings on the recorded market with the code of the live desk; several days of pricing rules are studied in the background, each replica claiming a day, with the report kept in `desk-state` (decision 0065); no Orleans nor messaging, so a run never weighs on live quoting (decision 0059) |
| Positions | `Positions.Api` | Books every executed trade exactly once into desk positions; REST reads of the positions and of the result of the desk over a period (`/positions/result`), priced with the recorded mids of the market history, read with the token of the trader who asks (decision 0076) |
| Token ledger | `TokenLedger.Api` | Accounts of the simulated dollar token of the desk: deposits, issuances, transfers, redemptions and the audit of the reserve; settles each `TradeExecuted`, the option delivered only against its premium ([decision 0083](decisions/0083-an-option-is-delivered-against-its-premium.md)), and pays the result of expired options at the delivery price the positions service reads ([decision 0084](decisions/0084-the-result-of-an-expired-option-is-paid-in-tokens.md)), neither of them while USDC has lost its peg ([decision 0085](decisions/0085-nothing-settles-while-the-reference-stablecoin-is-off-its-peg.md)); measures the margin of the clients who sold options and calls the collateral that is missing at any hour ([decision 0086](decisions/0086-a-client-who-sells-options-pledges-tokens.md)); copied on a test blockchain when one is configured, for show and never for settlement ([decision 0100](decisions/0100-the-token-is-copied-on-a-test-network.md)); reached by traders only ([decision 0082](decisions/0082-a-ledger-of-a-simulated-dollar-token.md)) |
| Request history | `RequestHistory.Api` | Archives every settled request for stream with the last prices it showed and the mark-out of its trade; traders browse every request and the mark-out summed per client and horizon (`/requests/mark-outs`, 31 days at most), a client reads only its own requests |
| Market news | `MarketNews.Api` | Economic calendar and venue announcements read from free official sources by every replica, kept in PostgreSQL, read by traders, and by the pricing engine over gRPC for the calendar (decision 0058) |
| Trader agent (off by default) | `TraderAgent.Api` | Answers one trader at a time from desk readings only, with Claude on Microsoft Foundry, streamed as server-sent events; conversations and the daily token count in `desk-state` (decision 0033) |
| Gateway | `Gateway` (`gateway`, `gateway-client`) | OIDC session in a `__Host-` cookie, YARP to the APIs with the user token, SignalR hubs for chains and requests for stream, per-trader rate limits, favourites, pricing sheets, MCP; the audience setting decides what is mapped |
| Cockpit and client site | `web` (one image) | Two Vite pages on one shell: the trader cockpit and the client site, served by nginx according to the host; a third page, the free exploration (Perspective), is framed by the cockpit from a host of its own that no gateway serves (decision 0063) |

## Bounded contexts and clean architecture

Each bounded context is split into layers whose dependencies point inwards only; `tests/Architecture.Tests` fails the build otherwise.

```mermaid
%%{init: {"theme": "base", "themeVariables": {"fontFamily": "Inter, Segoe UI, sans-serif", "fontSize": "14px", "lineColor": "#64748b", "edgeLabelBackground": "#ffffff", "clusterBkg": "#f8fafc"}}}%%
flowchart LR
    host["🚀 Host<br/><small>Api · Silo · Feeder<br/>composition root</small>"]:::edge
    adapters["🔌 Adapters<br/><small>EF Core · messaging · gRPC<br/>HTTP · venues</small>"]:::service
    usecases["🧩 UseCases<br/><small>application rules and ports</small>"]:::engine
    entities(("💎 Entities<br/><small>business rules,<br/>no dependency</small>")):::core
    contracts[["📜 Contracts<br/><small>integration events · topics<br/>protos · grain interfaces</small>"]]:::data

    host --> adapters --> usecases --> entities
    host --> contracts
    adapters --> contracts

    classDef edge fill:#ede9fe,stroke:#7c3aed,stroke-width:2px,color:#0f172a
    classDef service fill:#dcfce7,stroke:#16a34a,stroke-width:2px,color:#0f172a
    classDef engine fill:#ffe4e6,stroke:#e11d48,stroke-width:2px,color:#0f172a
    classDef core fill:#fef3c7,stroke:#b45309,stroke-width:3px,color:#0f172a
    classDef data fill:#f1f5f9,stroke:#475569,stroke-width:2px,color:#0f172a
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
| External and desk calls | REST with OpenAPI 3.1 generated at build into `api/`, linted by Spectral | Gateways → APIs |
| Trader stream | SignalR with MessagePack: snapshot, then deltas computed per trader with display-precision tolerance, periodic snapshot refresh, sequence gap detection | Gateways → cockpit and client site |
| AI assistants | MCP (Streamable HTTP), read-only tools, desk roles of the signed-in user | Cockpit gateway `/mcp` |

## Message topics

| Topic | Guarantee | Producer | Consumers |
|---|---|---|---|
| `market-data.venue-spot-ticks` | Latest value only | Feeder (every replica) | Silo (`VenueSpotTickHandler` → `UnderlyingGrain`) |
| `market-data.venue-traded-volume` | Latest value only, one message per finished second | Feeder (every replica) | Silo (`VenueTradedSecondHandler` → `UnderlyingGrain`, one delivery per venue second), then the hedge orders (POV and resting, decision 0055); Recorder (`VenueTradedSecondRecording`, competing) |
| `market-data.option-chain-quotes` | Latest value only | Feeder (every replica) | Silo (`OptionChainQuotesTickHandler` → `UnderlyingGrain` → `OptionChainGrain`) |
| `instruments.option-chain-listed` | Durable | Instruments (outbox) | — (audit, future consumers; decision 0036) |
| `instruments.option-chain-revised` | Durable | Instruments (outbox) | Silo (`OptionChainRevisedHandler`: chains reload their composition) |
| `pricing-parameters.underlying-parameters-changed` | Durable | PricingParameters (outbox) | Silo (`UnderlyingPricingParametersChangedHandler`) |
| `quoting.trades-executed` | Durable, idempotent by trade id | Quoting (grain state written first, then published) | Positions (competing consumer, booked exactly once), Token ledger (competing consumer, settled exactly once) |
| `quoting.requests-settled` | Durable | Quoting (when a request ends: traded, with its mark-out points once taken, rejected, cancelled, expired) | Positions (competing consumer, compared with the trades booked), RequestHistory (archive, read by traders and by the client that asked) |
| `desk.decisions-taken` | Durable, idempotent by decision id | PricingParameters (outbox: parameters forced or changed by a trader, for an underlying or one expiry) and TokenLedger (outbox: issuances asked and approved, accounts frozen and released); Pricing (desk marks) and Quoting (halts of the desk), kept in the grain state with the decision and published until the broker takes them | RequestHistory (table `desk_decisions`, exported every night with the decision log) |
| `messaging.dead-letters` | Durable | Every consumer, after 20 failed deliveries or an unreadable message | Operators (origin topic, consumer group, reason and attempts in headers) |

### Transports

The transport is chosen with `Messaging:Transport`; application code only knows `IMessagePublisher` and `IMessageHandler<T>`. Every transport passes the same contract suite (`tests/Messaging.ContractTests/MessageTransportContract.cs`) against real brokers.

| Mode | NATS | Redpanda | Dapr | Event Hubs (Kafka endpoint) | RabbitMQ |
|---|---|---|---|---|---|
| Latest value only | Core pub/sub, queue group when competing | Compacted topic | Component semantics | Event hub with short retention | Fanout exchange; own queue, or one queue per group, whose prices expire after 5 seconds |
| Durable, competing | JetStream durable pull consumer | Consumer group, offset stored on acknowledgement and committed every second | Component `messaging`, `consumerGroup={appID}` | As Redpanda | Quorum queue per group, first filled from the history of the topic |
| Durable, broadcast | JetStream ordered consumer | Every partition read by each instance, without a group | Component `messaging-broadcast`, `consumerGroup={uuid}` | As Redpanda | Exclusive queue per instance |

The messages are a contract: a durable topic still holds those of the previous release, and during a rolling update the pods of two releases read each other. `api/messages.json` describes each topic (its message, delivery, format and JSON schema) and is written by a test from the types themselves (`UPDATE_MESSAGE_CONTRACTS=1 dotnet test tests/Messaging.Tests -- --filter-class "*MessageContractsTests"`), which fails when the document is stale or a topic is missing from it. The `contracts` group compares it with the one of the base branch: a field may be added when messages already sent can do without it (nullable or with a default); a field or a topic removed, a type, format or delivery changed, a new mandatory field or an enumeration value added or removed is refused, unless the title of the pull request declares a breaking change.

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
%%{init: {"theme": "base", "themeVariables": {"fontFamily": "Inter, Segoe UI, sans-serif", "fontSize": "14px", "actorBkg": "#ffffff", "actorBorder": "#64748b", "noteBkgColor": "#fef3c7", "noteBorderColor": "#b45309", "signalColor": "#334155", "signalTextColor": "#0f172a"}}}%%
sequenceDiagram
    autonumber
    box rgb(255, 247, 237) Outside
        participant V as 🏦 Venue WebSocket
    end
    box rgb(240, 253, 244) Market data
        participant F as 📡 Feeder pair (A and B)
        participant B as 📨 Bus
    end
    box rgb(255, 241, 242) Pricing engine
        participant U as UnderlyingGrain
        participant C as OptionChainGrain
    end
    box rgb(245, 243, 255) Edge
        participant G as 🛡️ Gateways
    end
    box rgb(239, 246, 255) Browser
        participant D as 🖥️ Cockpit · 🌐 Client site
    end

    V->>F: ticker / trade (venue timestamp)
    F->>F: OptionQuoteBook / VenueSpotBook keep the latest per instrument
    F->>B: every 100 ms (spot) or 250 ms (option chains), only what changed
    B->>U: venue-spot-ticks, option-chain-quotes (from both feeders)
    U->>U: keep the newest per venue by venue timestamp, drop duplicates
    U->>C: composite spot, venue chain quotes (one-way, ignore older)
    C->>C: mark changed, timer revalues at most every 250 ms
    C-->>G: IAsyncEnumerable of columnar updates (latest value only)
    G->>G: OptionChainFeed shares one upstream per chain across traders
    Note over G: client audience: desk fair, desk volatility<br/>and unlicensed venue quotes become unknown
    G-->>D: snapshot, then deltas of what each viewer would see change
```

### Request for stream, trade and booking

```mermaid
%%{init: {"theme": "base", "themeVariables": {"fontFamily": "Inter, Segoe UI, sans-serif", "fontSize": "14px", "actorBkg": "#ffffff", "actorBorder": "#64748b", "noteBkgColor": "#fef3c7", "noteBorderColor": "#b45309", "signalColor": "#334155", "signalTextColor": "#0f172a"}}}%%
sequenceDiagram
    autonumber
    box rgb(239, 246, 255) Client
        participant Cl as 🌐 Client site
        participant GL as 🛡️ gateway-client
    end
    box rgb(255, 241, 242) Pricing engine
        participant Q as QuoteStreamGrain
        participant C as OptionChainGrain
        participant V as 💾 desk-state
    end
    box rgb(240, 253, 244) Downstream
        participant B as 📨 Bus
        participant P as 📒 Positions
        participant H as 🗂️ RequestHistory
    end
    box rgb(245, 243, 255) Trader
        participant T as 🖥️ Cockpit blotter
    end

    Cl->>GL: RequestStream(option, quantity)
    GL->>Q: open (desk limits, halt, client identity)
    Q->>C: follow theoretical values
    loop every Quoting:RefreshInterval
        C-->>Q: theoretical value, screen, tick size
        Q->>V: journal a new quote version only when the price changes
        Q-->>Cl: executable bid and ask, version, validity
        Q-->>T: blotter view with the pricing trace
    end
    Cl->>GL: Accept(version, side, price seen)
    GL->>Q: last look: validity, version, price no worse for the client
    Q->>V: journal the trade and its legs
    Q-->>Cl: traded
    Q->>B: TradeExecuted per leg (message id = trade id)
    B->>P: competing consumer books once per trade id
    Q->>B: QuoteRequestSettled
    B->>H: archive, read back on "My trades"
```

### Reference data reconciliation

```mermaid
%%{init: {"theme": "base", "themeVariables": {"fontFamily": "Inter, Segoe UI, sans-serif", "fontSize": "14px", "actorBkg": "#ffffff", "actorBorder": "#64748b", "signalColor": "#334155", "signalTextColor": "#0f172a"}}}%%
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
| Gateways (`gateway`, `gateway-client`) | The session lives in the cookie, encrypted by a key ring shared in Valkey; the desk opens SignalR WebSockets without negotiation, so any pod of an audience serves any request |
| APIs | The outbox is dispatched by every pod (`FOR UPDATE SKIP LOCKED`); a resend already stored by the broker is a success; a concurrent listing on two pods answers 201 and 409 |
| Positions | Competing consumer, idempotent by trade id, optimistic versioning |
| Token ledger | Accounts locked in one order, then the reserve, in one transaction per movement; a movement is recorded once by its identifier |
| Silo | Orleans places each grain once in the cluster; grain state that must survive is in Valkey |

Proven by `Gateway.IntegrationTests` (two gateways on one Valkey), `TwoApiPodsTests` (two APIs on one database and broker), `Pricing.Grains.Tests` (two interleaved feeders, silo failure) and the transport contract (resend of a durable message).

## Data stores

| Store | Owner | Content |
|---|---|---|
| PostgreSQL, schema `instruments` | Instruments | Option contracts, venue listings, outbox |
| PostgreSQL, schema `pricing_parameters` | PricingParameters | Versioned parameters, outbox |
| PostgreSQL, schema `positions` | Positions | Positions, booked trades, legs of the settled requests |
| PostgreSQL, schema `token_ledger` | Token ledger | Token accounts, movements, reserve, trades to settle, options delivered, delivery prices kept |
| PostgreSQL, schema `market_news` | MarketNews | Economic events, venue announcements (92 days) and the last reading of each source |
| PostgreSQL, schema `request_history` | RequestHistory | Settled requests for stream, their legs and outcome |
| Valkey `orleans-clustering` | Silo, feeders | Orleans membership, feed claims of the feeder pairs (rebuilt in seconds) |
| Valkey `desk-state` (append-only file and snapshots) | Silo, gateways, backtester | `quoting` and `desk` grain storage, request journals (or snapshots, `Quoting:RequestMemory`); Data Protection key ring, revoked sessions, favourite chains and pricing sheets per trader; studies of pricing rules, thirty days |

Each service owns its database and schema; nothing lives in `public`. Migrations run once per release with the owner role (Helm hook or Argo CD job); pods use a DML-only role.

## Deployment topology

```mermaid
%%{init: {"theme": "base", "themeVariables": {"fontFamily": "Inter, Segoe UI, sans-serif", "fontSize": "14px", "lineColor": "#64748b", "edgeLabelBackground": "#ffffff"}}}%%
flowchart TB
    subgraph Mac["💻 Workstation"]
        proxy["🔀 pricing-gateway-proxy<br/><small>127.0.0.1:8443</small>"]:::edge
        subgraph VM["🐧 Podman machine pricing · 8 vCPU · 12 GB"]
            reg[("📦 pricing-registry<br/><small>OCI images and the deployment artifact</small>")]:::data
            subgraph K8s["☸️ Cluster API workload cluster · Kubernetes 1.37"]
                direction TB
                argocd["🐙 argocd<br/><small>one Application per Helmfile release</small>"]:::edge
                gwns["🚦 envoy-gateway-system<br/><small>desk.&lt;host&gt; · client.&lt;host&gt;</small>"]:::edge
                pricing["🏛️ pricing<br/><small>cockpit and client gateways · services · silo<br/>PostgreSQL clusters · Keycloak · NATS · Valkey · flagd</small>"]:::service
                cnpg["🐘 cnpg-system<br/><small>CloudNativePG operator, Barman plugin</small>"]:::data
                infra["🔧 cert-manager · external-secrets<br/>capi-system · capd-system"]:::data
                mon["📊 monitoring<br/><small>on demand</small>"]:::data
            end
        end
    end

    reg -- "images, artifact" --> argocd
    argocd --> pricing & cnpg & gwns & infra & mon
    proxy --> gwns
    gwns --> pricing

    classDef edge fill:#ede9fe,stroke:#7c3aed,stroke-width:2px,color:#0f172a
    classDef service fill:#dcfce7,stroke:#16a34a,stroke-width:2px,color:#0f172a
    classDef data fill:#f1f5f9,stroke:#475569,stroke-width:2px,color:#0f172a
    style Mac fill:#f8fafc,stroke:#94a3b8,color:#0f172a
    style VM fill:#f1f5f9,stroke:#94a3b8,color:#0f172a
    style K8s fill:#eff6ff,stroke:#93c5fd,color:#0f172a
```

The same Helmfile (`deploy/helmfile.yaml.gotmpl`) describes `local`, `workstation`, `staging`, `sandbox` and `production`. On the workstation, Helmfile pre-renders every release (`eng/renderDeploymentCommand.ts`), the manifests are pushed as an OCI artifact, and Argo CD applies one application per release. Remote environments are delivered by an Argo CD `ApplicationSet` over the same Helmfile. Details: [running.md](running.md) and [configuration.md](configuration.md).

## Concurrency model

| Where | Model |
|---|---|
| Grains | Single-threaded turns; `OptionChainGrain` is reentrant and mutates state only synchronously between awaits |
| Feeder books (`OptionQuoteBook`, `VenueSpotBook`) | `lock (object)` around in-memory books shared by venue readers and the relay |
| Gateway feeds (`OptionChainFeeds`, `OptionChainFeed`) | One upstream grain stream per chain shared by every trader; readers wait on their own completion source |
| Messaging (`TopicProvisioningCache`) | Concurrent dictionary of lazy provisioning tasks |

Every one of these types is named by a Coyote scenario (`[ExploresConcurrencyOf]`) and explored systematically in strict mode: an uncontrolled call or an exploration without a path fails the test. See [quality.md](quality.md).
