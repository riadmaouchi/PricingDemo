<div align="center">

# Pricing Platform

**Real-time crypto option pricing, quoting and risk — built as resilient, active-active microservices.**

[![CI](https://github.com/riadmaouchi/PricingDemo/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/riadmaouchi/PricingDemo/actions/workflows/ci.yml)
[![Watches](https://github.com/riadmaouchi/PricingDemo/actions/workflows/watches.yml/badge.svg?branch=main)](https://github.com/riadmaouchi/PricingDemo/actions/workflows/watches.yml)
[![Quality Gate](https://sonarcloud.io/api/project_badges/measure?project=riadmaouchi_PricingDemo&metric=alert_status)](https://sonarcloud.io/summary/new_code?id=riadmaouchi_PricingDemo)
[![Coverage](https://sonarcloud.io/api/project_badges/measure?project=riadmaouchi_PricingDemo&metric=coverage)](https://sonarcloud.io/summary/new_code?id=riadmaouchi_PricingDemo)
[![Maintainability](https://sonarcloud.io/api/project_badges/measure?project=riadmaouchi_PricingDemo&metric=sqale_rating)](https://sonarcloud.io/summary/new_code?id=riadmaouchi_PricingDemo)
[![Rules proved](https://img.shields.io/endpoint?url=https%3A%2F%2Friadmaouchi.github.io%2FPricingDemo%2Fbadges%2Frules.json)](https://riadmaouchi.github.io/PricingDemo/)
[![Mutation score](https://img.shields.io/endpoint?url=https%3A%2F%2Friadmaouchi.github.io%2FPricingDemo%2Fbadges%2Fmutation.json&logo=stryker)](docs/quality.md)
[![Release](https://img.shields.io/github/v/release/riadmaouchi/PricingDemo?sort=semver)](https://github.com/riadmaouchi/PricingDemo/releases)
![Supply chain](https://img.shields.io/badge/supply%20chain-SBOM%20%C2%B7%20SLSA%20%C2%B7%20cosign-0A7BBB)

![.NET](https://img.shields.io/badge/.NET-11-512BD4?logo=dotnet&logoColor=white)
![Orleans](https://img.shields.io/badge/Orleans-10-512BD4)
![Aspire](https://img.shields.io/badge/Aspire-17-6E4AFF)
![React](https://img.shields.io/badge/React-19-61DAFB?logo=react&logoColor=black)
![Kubernetes](https://img.shields.io/badge/Kubernetes-Helm%20%C2%B7%20Argo%20CD-326CE5?logo=kubernetes&logoColor=white)
![Dagger](https://img.shields.io/badge/CI-Dagger-000000?logo=dagger&logoColor=white)

[Architecture](docs/architecture.md) · [Run it](docs/running.md) · [Domain](docs/domain.md) · [Project site](https://riadmaouchi.github.io/PricingDemo/) · [Rules the tests prove](https://riadmaouchi.github.io/PricingDemo/rules/) · [Quality](docs/quality.md) · [Decisions](docs/decisions/README.md)

</div>

---

## What it does

A reference data service consolidates the listed option chains of four venues, pricing parameters are calibrated on market sources, a composite spot index is fed by seven venues, and an Orleans valuation engine revalues whole chains and fits a volatility smile on every change. Clients request streams of executable two-way prices on their own site; traders price them from a cockpit around the desk's own view of volatility; trades are booked into desk positions and every settled request is archived. Two Backend-for-Frontend gateways serve the two front doors, each sending only what its audience may see.

| | |
|---|---|
| **Pricing** | Black-Scholes per strike with greeks, SVI smile per expiry, eSSVI surface free of static arbitrage, market carry from put-call parity and venue futures |
| **Trading** | Requests for stream with last look, multi-leg strategies and calendars, desk volatility marks and desk fair price, risk limits and a desk halt, pricing trace on every quote, pricing sheets per trader |
| **Resilience** | Every replica active (no leader election), A/B feeds deduplicated on venue timestamps, transactional outbox, conflation at every stage, explicit degradation |
| **Messaging** | One abstraction over NATS JetStream, Redpanda, Dapr and Azure Event Hubs, proven by one contract test suite |

## Engineering at a glance

| | |
|---|---|
| **Backend** | .NET 11, Orleans 10, ASP.NET Core, EF Core, gRPC, SignalR (MessagePack), YARP |
| **Data** | PostgreSQL (CloudNativePG), Valkey |
| **Front ends** | Trader cockpit and client site, two pages of one React 19 app: Vite, shadcn/ui, AG Grid, uPlot, TanStack Query |
| **Identity** | Keycloak (OIDC), BFF cookie session, roles per hub method |
| **Run modes** | Aspire for daily work, Kubernetes on the workstation (Cluster API + Argo CD on Podman), any cluster with Helmfile, GitOps environments |
| **CI** | One Dagger module, identical on a laptop and on any runner; pull requests run only what their change can break |

| Quality gate | How it is enforced |
|---|---|
| Architecture | Clean architecture per bounded context, checked by ArchUnitNET |
| Tests | Over 2,000 rules proved by tests, [published every night](https://riadmaouchi.github.io/PricingDemo/rules/) (examples, FsCheck properties, Orleans test cluster, Testcontainers), Vitest and Playwright for the desk |
| Mutation | Stryker.NET and Stryker JS: the score of a changed project never decreases and breaks below 80 %, or below the measured floor of a newly mutated project until its tests reach 80 |
| Concurrency | Coyote systematic exploration of every lock and shared collection |
| Performance | BenchmarkDotNet allocation budgets, render and bundle budgets for the desk |
| Code quality | SonarCloud with coverage, InspectCode with zero tolerated finding, Roslyn analyzers, Biome, knip |
| Supply chain | Locked restores, SBOM, SLSA provenance, OpenVEX, keyless cosign signatures, daily advisory watches |

---

## Architecture at a glance

```mermaid
%%{init: {"theme": "base", "themeVariables": {"fontFamily": "Inter, Segoe UI, sans-serif", "fontSize": "15px", "lineColor": "#64748b", "edgeLabelBackground": "#ffffff"}}}%%
flowchart LR
    venues[["🏦 Venues<br/><small>Deribit · OKX · Bybit · Binance<br/>Coinbase · Kraken · Bitstamp</small>"]]:::outside
    feed["📡 Feeders<br/><small>A/B pairs · conflated</small>"]:::service
    bus[("📨 Bus<br/><small>NATS · Redpanda<br/>Dapr · Event Hubs</small>")]:::data
    engine{{"⚙️ Pricing engine<br/><small>Orleans · smiles · theoretical<br/>values · requests for stream</small>"}}:::engine
    gateways["🛡️ Gateways<br/><small>BFF · SignalR</small>"]:::edge
    cockpit(["👩‍💼 Trader cockpit"]):::front
    site(["🧑‍💻 Client site"]):::front
    books["📚 Reference and books<br/><small>instruments · parameters<br/>positions · request history</small>"]:::service

    venues == ticks ==> feed == quotes ==> bus ==> engine == "snapshot + deltas" ==> gateways
    gateways ==> cockpit
    gateways ==> site
    books <-. "listings, parameters, trades" .-> engine

    classDef outside fill:#fff7ed,stroke:#ea580c,stroke-width:2px,stroke-dasharray:5 3,color:#1f2937
    classDef service fill:#dcfce7,stroke:#16a34a,stroke-width:2px,color:#0f172a
    classDef data fill:#f1f5f9,stroke:#475569,stroke-width:2px,color:#0f172a
    classDef engine fill:#ffe4e6,stroke:#e11d48,stroke-width:2px,color:#0f172a
    classDef edge fill:#ede9fe,stroke:#7c3aed,stroke-width:2px,color:#0f172a
    classDef front fill:#dbeafe,stroke:#2563eb,stroke-width:2px,color:#0f172a
```

From a venue tick to a trader screen in one line; the two front doors, the containers, the flows and the deployment are drawn in [docs/architecture.md](docs/architecture.md).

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
| [Setting up Azure](docs/azure-setup.md) | Where each identifier and key goes, the Key Vault and its secret names, Entra ID, Foundry, in the order to do it |
| [Market data, pricing and trading](docs/domain.md) | Venues, reference data, valuation model, volatility smile, market carry, crossed markets, signals, requests for stream, strategies, positions |
| [The desk](docs/desk.md) | Views and features of the trading desk, its wire contract and its quality gates |
| [Quality and CI](docs/quality.md) | Testing pyramid, quality gates, Dagger pipeline, mutation testing, concurrency testing, benchmarks and budgets |
| [Project site](https://riadmaouchi.github.io/PricingDemo/) | The platform at a glance, its guides and decisions, the [rules the tests prove](https://riadmaouchi.github.io/PricingDemo/rules/) (every test name read as a business rule, by context and subject, with its outcome and the commit that proved it) and its [quality](https://riadmaouchi.github.io/PricingDemo/quality/) (mutation per project, CI budgets, allocation budgets); published every night |
| [Feed licences](docs/feed-licences-2026-12-17.md) | What the terms of each market data source allow: internal use, redistribution to clients, actions before commercial use |
| [UI redesign plan](docs/ui-redesign-plan-2026-12-17.md) | A dealer cockpit that opens on its request inbox and prices against the market, and a classic client trading app, sharing only a kit |
| [UI gap plan](docs/ui-gap-plan-2026-12-17.md) | What Paradigm, Deribit Block RFQ, Reactive Trader and the bank platforms do that the two apps do not yet, ordered |
| [UI overhaul plan](docs/ui-overhaul-plan-2026-12-19.md) | What both applications look like today, what the best platforms do better, and the overhaul in six waves: foundation, client app, cockpit |
| [Feature challenge](docs/ui-feature-challenge-2026-12-20.md) | Each capability of the best taker platforms and dealer cockpits against what the client app and the cockpit do, and the order to close the gaps |
| [Execution algorithms, backtests, allowed actions, desktop cockpit](docs/execution-and-affordances-plan-2026-12-22.md) | TWAP, VWAP and POV for the desk hedge, client parent orders, passive slices, backtests of quoting rules and hedges on recorded days, the actions a response allows instead of full HATEOAS, and the cockpit as a Tauri desktop app |
| [Libraries worth adding](docs/libraries-plan-2026-12-22.md) | Vitest browser mode, QLNet as a pricing oracle, a market history store, agent evaluation, TanStack Table if AG Grid is not licensed, Perspective; later Kargo, Lightweight Charts, Comlink, A2A |
| [CI/CD improvement plan](docs/ci-cd-improvement-plan-2026-12-17.md) | What the pipeline still lacks: a main that cannot break silently, trustworthy and fast checks, readable failures, delivery to staging and production, supply chain |
| [Architecture improvement plan](docs/architecture-improvement-plan-2026-12-17.md) | What remains after the review of 9 December and the client site split: money path, isolation of quoting, front doors, market inputs, operability, in order |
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
  Quoting/            Quoting.{Entities,UseCases,Contracts,Adapters,Grains}   hosted by Pricing.Silo; Quoting.Backtester replays hedges on the recorded market
  Positions/          Positions.{Entities,UseCases,Adapters,Api}
  RequestHistory/     RequestHistory.{Entities,UseCases,Adapters,Api}   archive of settled requests
  MarketNews/         MarketNews.{Entities,UseCases,Adapters,Api}   economic calendar and venue announcements
  Gateway/            Gateway (BFF, YARP, SignalR hubs, MCP), deployed twice: cockpit and client audiences
  Messaging/          Messaging abstraction, NATS, Redpanda, Dapr, outbox, transports
  Platform/           AppHost (Aspire), ServiceDefaults, HttpApiConventions, FeatureFlags
web/                  Trader cockpit and client site (React, Vite), Playwright end-to-end tests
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

## License

[MIT](LICENSE). Security issues: see [SECURITY.md](.github/SECURITY.md).
