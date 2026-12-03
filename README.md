# Pricing Platform

Real-time option pricing platform for crypto options: a reference data service that consolidates listed option chains across venues, pricing parameters calibrated on market sources, a composite spot index fed by seven venues, an Orleans valuation engine that revalues whole chains and fits a volatility smile, requests for stream with executable two-way prices, desk positions, a secure Backend-for-Frontend gateway and a web trading desk.

Built for **resilience**: virtual actors reactivated automatically, an interchangeable messaging middleware, a transactional outbox, conflation at every stage, every replica active (no leader election), and explicit degradation (a stale spot is flagged, never hidden).

| | |
|---|---|
| Backend | .NET 11, Orleans 10, ASP.NET Core, EF Core, gRPC, SignalR (MessagePack), YARP |
| Messaging | NATS JetStream, Redpanda or Dapr behind one abstraction |
| Data | PostgreSQL (CloudNativePG), Valkey |
| Desk | React 19, Vite, shadcn/ui, AG Grid, uPlot, TanStack Query |
| Identity | Keycloak (OIDC), BFF cookie session |
| Run modes | Aspire (daily work), Kubernetes on the workstation (Cluster API + Argo CD on Podman), any cluster with Helmfile, GitOps environments |
| CI | One Dagger module, identical on a laptop and on any runner |

---

## Architecture at a glance

```mermaid
flowchart LR
    subgraph Venues[Public venues]
        DRB[Deribit]
        BIN[Binance]
        BYB[Bybit]
        OKX[OKX]
        SPOT[Coinbase · Kraken · Bitstamp]
        FRED[FRED]
    end

    subgraph Platform[Pricing platform]
        FEED[MarketData.Feeder<br/>A/B feeds, conflation]
        INS[Instruments.Api<br/>listed chains]
        PAR[PricingParameters.Api<br/>vol, rates, dividends]
        SILO[Pricing.Silo<br/>Orleans: pricing + quoting]
        POS[Positions.Api<br/>desk positions]
        GW[Gateway<br/>BFF · YARP · SignalR]
        WEB[Desk<br/>React]
        BUS[(NATS / Redpanda / Dapr)]
        PG[(PostgreSQL)]
        VK[(Valkey)]
        KC[Keycloak]
    end

    DRB & BIN & BYB & OKX & SPOT -- WebSocket ticks --> FEED
    DRB & BIN & BYB & OKX -- listings --> INS
    DRB & BIN & FRED -- calibration --> PAR
    FEED -- spot and option quotes --> BUS
    INS & PAR -- outbox events --> BUS
    BUS --> SILO
    SILO -- trades --> BUS --> POS
    SILO -- gRPC --> INS & PAR
    INS & PAR & POS --- PG
    SILO & GW --- VK
    GW -- Orleans streaming --> SILO
    GW -- REST with the user token --> INS & PAR & POS
    WEB -- SignalR snapshot then deltas --> GW
    WEB & GW -- OIDC --> KC
```

The full description, with the bounded contexts, the flows and the deployment topology, is in [docs/architecture.md](docs/architecture.md).

---

## Quick start

Install and check the workstation tools once (idempotent, versions pinned by `mise.toml` and `mise.lock`):

```bash
eng/workstation-tooling.sh install
dotnet dev-certs https --trust
```

Then pick a run mode:

| Mode | Command | When |
|---|---|---|
| Aspire, NATS | `mise run dev` | Daily work: every service, two Orleans silos, two feeders, two gateways and the desk on https://localhost:5173 |
| Aspire, Redpanda | `dotnet run --project src/Platform/AppHost -- --Messaging:Transport=Redpanda` | Work on the Kafka-compatible transport |
| Aspire, Dapr | `dotnet run --project src/Platform/AppHost -- --Messaging:Transport=Dapr` | Work on the Dapr transport (needs `dapr init --slim`) |
| Kubernetes on the workstation | `mise run platform:create`, then `mise run platform:open` | Validate a real deployment: Cluster API, Argo CD, CloudNativePG, Envoy Gateway |
| An existing cluster | `eng/deploy-local.sh` | Docker Desktop, OrbStack or any kubeconfig context |
| GitOps environments | Argo CD `ApplicationSet` over the same Helmfile | Staging and production |

Sign in to the desk with `trader` / `trader`, click **Synchronize** then **Calibrate** in the Markets view on a fresh database, and pick an underlying.

Every mode, with its prerequisites, URLs and verification steps, is described in [docs/running.md](docs/running.md).

---

## Documentation

| Document | Content |
|---|---|
| [Architecture](docs/architecture.md) | Bounded contexts, clean architecture, communication styles, message topics, Orleans grains, sequence diagrams, deployment topology, active-active replicas |
| [Running the platform](docs/running.md) | Every run mode, first session, URLs and accounts, verification, workstation sizing |
| [Command reference](docs/commands.md) | mise tasks, .NET, desk, Dagger functions, engineering scripts, Helm and Kubernetes |
| [Configuration](docs/configuration.md) | Settings of every service with defaults, feature flags, deployment environments and component switches, secrets |
| [Market data, pricing and trading](docs/domain.md) | Venues, reference data, valuation model, volatility smile, market carry, crossed markets, signals, requests for stream, strategies, positions |
| [The desk](docs/desk.md) | Views and features of the trading desk, its wire contract and its quality gates |
| [Quality and CI](docs/quality.md) | Testing pyramid, quality gates, Dagger pipeline, mutation testing, concurrency testing, benchmarks and budgets |
| [Operations](docs/operations.md) | Observability, dashboards, alerts, troubleshooting, footprint |
| [Security](docs/security.md) | Identity, APIs, services, Kubernetes, encryption, images, supply chain |
| [Benchmarks](docs/benchmarks.md) | Every measured optimisation with before and after numbers |
| [Capacity](docs/capacity.md) | How many instruments the platform takes, projected from measured footprints |
| [Decisions](docs/decisions/README.md) | Architecture decision records |
| [Pitfalls](docs/pitfalls.md) | Failures already met on this platform and the rule that prevents each one |
| [CLAUDE.md](CLAUDE.md) | Contribution rules: naming, tests, performance, concurrency, security |

---

## Repository layout

```
src/
  Instruments/        Instruments.{Entities,UseCases,Adapters,Contracts,Api}
  PricingParameters/  PricingParameters.{Entities,UseCases,Adapters,Contracts,Api}
  MarketData/         MarketData.{Entities,UseCases,Adapters,Contracts,Feeder}
  Pricing/            Pricing.{Entities,UseCases,Adapters,Contracts,Grains,Silo}
  Quoting/            Quoting.{Entities,Contracts,Grains}   hosted by Pricing.Silo
  Positions/          Positions.{Entities,UseCases,Adapters,Api}
  Gateway/            Gateway (BFF, YARP, SignalR hubs)
  Messaging/          Messaging abstraction, NATS, Redpanda, Dapr, outbox, transports
  Platform/           AppHost (Aspire), ServiceDefaults, HttpApiConventions, FeatureFlags
web/                  Trading desk (React, Vite), Playwright end-to-end tests
tests/                Unit, property, Orleans, contract, integration, architecture, Coyote tests
benchmarks/           BenchmarkDotNet benchmarks and the allocation budget
api/                  OpenAPI 3.1 documents generated at build
deploy/               Helmfile, Helm chart, environments, Cluster API, Keycloak image, flagd
ci/                   Dagger module (TypeScript)
eng/                  Engineering scripts behind the mise tasks
docs/                 This documentation
```

## Contributing

The non-negotiable rules are in [CLAUDE.md](CLAUDE.md): no comments in code (names carry intent), business vocabulary, clean architecture enforced by tests, benchmarks for every optimisation, mutation score never decreasing, Coyote scenarios for shared state, time read through `TimeProvider`, every check in Dagger, every replica active.
