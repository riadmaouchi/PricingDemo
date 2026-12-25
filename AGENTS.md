# Pricing Platform

Option pricing platform built as resilient microservices on .NET 11, Orleans 10, Aspire 17, React 19, Kubernetes (Helm) and Dagger CI.

## Non-negotiable rules

- **No comments in code.** Names of types, methods and variables must make intent explicit. Generated code (EF migrations) is stripped by `eng/add-migration.sh`.
- **No attribution.** Never add `Co-Authored-By` or "Generated with Codex" lines to commits or pull requests.
- **Business vocabulary first.** Name things the way an option trader would (see glossary). Technical words are only acceptable inside technical adapters (messaging, persistence, hosting).
- **No catch-all names.** No project, namespace or type named `Core`, `Domain`, `Common`, `Shared`, `Helpers`, `Utils`, `Manager`. Enforced by `tests/Architecture.Tests`.
- **Performance claims need a benchmark.** Any optimization ships with a BenchmarkDotNet benchmark (`[MemoryDiagnoser]`) and before/after numbers recorded in `docs/benchmarks.md`. Never claim a gain without measuring it.
- **Tests must be proven.** Run Stryker.NET on the projects you change; the mutation score must not decrease (CI breaks below 80).
- **Concurrent code needs Coyote.** Any shared mutable state outside an Orleans grain (feeds, caches, conflation boards) gets a systematic concurrency scenario in `tests/Concurrency.Scenarios`, run by `tests/Concurrency.Tests`. Coyote 1.7 controls `Monitor` but not `System.Threading.Lock` nor `ConfigureAwait(ConfigureAwaitOptions)`: use `lock (object)` and try/catch in Coyote-tested types.
- **Every check runs in Dagger.** A new kind of check becomes a function in its file of `ci/src/checks`, exposed by `ci/src/index.ts`, added to `checks` and to `checkFilesByGroup` (`ci/plan/pipelineChecks.ts`), so that only the changes it concerns run it.
- **Previews are allowed** when the stable package lags behind .NET 11.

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
| PricingParameters | `PricingParameters.Api` | Versioned volatility, rates, dividends; calibration from Deribit DVOL and FRED |
| MarketData | `MarketData.Feeder` | Composite index price (median of venues) published as conflated ticks |
| Pricing | `Pricing.Silo` | Orleans grains: `UnderlyingGrain` conflates spot, `OptionChainGrain` revalues a whole chain and streams theoretical values |
| Gateway | `Gateway` | BFF: OIDC cookie session, YARP to APIs with the user token, SignalR snapshot/delta streams |
| Desk UI | `web` | React desk showing option chains |

### Communication

- **State propagation**: messaging abstraction (`Messaging`), outbox for events born in a database transaction.
- **Hot path**: Orleans calls and `IAsyncEnumerable` streaming grain calls.
- **Synchronous internal reads**: gRPC (`Protos/` in Contracts, linted by buf), client-side round robin in Kubernetes (`dns:///` addresses).
- **External and UI**: REST with OpenAPI 3.1 documents generated at build into `api/`, linted by Spectral (`api/.spectral.yaml`).
- **Trader stream**: snapshot then deltas per trader, computed against what that trader was last sent with display-precision tolerance; periodic snapshot refresh; sequence/base-sequence gap detection in the UI.

### Messaging transports

Selected with `Messaging:Transport` (`Nats`, `Redpanda`, `Dapr`); application code only knows `Messaging`. Every transport must pass `tests/Messaging.ContractTests/MessageTransportContract.cs`.

| Mode | NATS | Redpanda | Dapr |
|---|---|---|---|
| `LatestValueOnly` | Core pub/sub, queue group when competing | Compacted topic | Component semantics |
| `Durable` + `Competing` | JetStream durable pull consumer | Consumer group, offset committed on ack | Component `messaging`, `consumerGroup={appID}` |
| `Durable` + `Broadcast` | JetStream ordered consumer | One group per instance | Component `messaging-broadcast`, `consumerGroup={uuid}` |

Handlers must be idempotent (at-least-once delivery): compare versions or sequences, never assume exactly-once.

## Glossary

| Term | Meaning in code |
|---|---|
| Option chain | All listed options of one underlying for one expiry date (`OptionChainKey`) |
| Listed option | One contract of a chain: right (call/put) and strike (`ListedOption`) |
| Expiry slice | Discount factors and time scaling shared by every option of an expiry (`ExpirySlice`) |
| Underlying market | Spot, volatility, rate and dividend yield used to value (`UnderlyingMarket`) |
| Theoretical value | Model price of an option, with its greeks (`OptionValuation`) |
| Pricing sheet | Revaluation state of one chain: latest spot, parameters, valuations (`OptionChainPricingSheet`) |
| Revalue | Recompute the theoretical values of a chain |
| Spot quote | Price of the underlying at an instant (`SpotQuote`) |
| Stale spot | Spot older than the staleness threshold; values are flagged, never hidden |
| Composite index | Median of fresh venue quotes of an underlying (`CompositeIndex`) |
| Venue | Exchange providing quotes or listings (Deribit, Binance, OKX, Bybit, Coinbase, Kraken, Bitstamp) |
| Calibration | Setting pricing parameters from market sources |
| Trader board | What one trader currently sees for a chain; fed by snapshot and delta messages |
| Venue listing | How a venue trades a contract: venue symbol, premium currency, contract multiplier, minimum quantity, tick sizes (`VenueListing`) |
| Tick size schedule | Tick sizes by price step; bids round down, asks round up (`TickSizeSchedule`) |
| Reconciliation | Aligning listed chains with what venues offer now: list, revise, delist, never on a venue outage (`ReconcileOptionChains`) |
| Delisting | A venue stops trading a contract; the listing is kept with `DelistedAt`, never deleted |

## Commands

```bash
dotnet build PricingDemo.slnx
dotnet test PricingDemo.slnx
dotnet test tests/Pricing.Entities.Tests -- --filter-method "*Put_call*"
dotnet run --project src/Platform/AppHost
dotnet run --project src/Platform/AppHost -- --Messaging:Transport=Redpanda
dotnet run --project src/Platform/AppHost -- --Messaging:Transport=Dapr
dotnet run -c Release --project benchmarks/Pricing.Benchmarks -- --filter "*" --job short
cd tests/Pricing.Entities.Tests && dotnet stryker --project Pricing.Entities.csproj
eng/add-migration.sh src/Instruments/Instruments.Adapters <MigrationName>
cd web && npm test && npm run lint && npm run build
dagger call checks --docker-socket=/var/run/docker.sock
dagger call publish-signed-images --registry=... --username=... --password=env:REGISTRY_PASSWORD --tag=... --identity-token=env:SIGSTORE_ID_TOKEN
helm template pricing deploy/helm/pricing-platform --set messaging.transport=Redpanda --set brokers.nats=false --set brokers.redpanda=true
docker run --rm -v "$PWD/deploy/helm/pricing-platform:/apps" helmunittest/helm-unittest -f 'tests/*_test.yaml' .
eng/workstation-tooling.sh install|status|uninstall
mise run platform:verify
mise run platform:create
mise run platform:sync
mise run platform:open
mise run platform:k9s
mise run platform:destroy
eng/deploy-local.sh
dotnet dev-certs https --trust
eng/smoke-test-local.sh
DESK_URL=https://pricing.localtest.me:8443 COOKIE_JAR=.local/trader.cookies eng/smoke-test-local.sh
node eng/watch-option-chain.mjs http://localhost:5173 "<session cookie>" BTC 2026-12-25 15
```

Deployment is fully declarative in `deploy/helmfile.yaml.gotmpl` (environments `local`, `workstation`, `staging`, `production`); Argo CD renders that same Helmfile through its CMP plugin. The workstation cluster is declared with Cluster API (`deploy/cluster-api/`: ClusterClass, `Cluster`, CAAPH `HelmChartProxy` for Cilium and Argo CD, `ClusterResourceSet` for storage) on a dedicated Podman machine, pivoted to manage itself, and fed by an OCI artifact of `deploy/`. Workstation tools are pinned in `mise.toml`/`mise.lock`; never install a tool by hand or with brew in a script. Every chart change needs a helm-unittest case in `deploy/helm/pricing-platform/tests`. Secrets are generated inside the cluster once by External Secrets Operator (`Password` generator, `ExternalSecret` with `refreshPolicy: CreatedOnce`); the chart never renders a secret value, so renders are reproducible. Never use `lookup` or `rand*` in a chart: Argo CD and offline renders do not support `lookup`, so every render would rotate passwords. Never commit a secret.

Local development needs Podman (installed by `eng/workstation-tooling.sh`); Docker Desktop is not used. Dapr mode needs the Dapr CLI (`dapr init --slim`). Development identities: user `trader` / `trader` in the Keycloak realm `pricing`.

## Testing pyramid

| Project | Kind |
|---|---|
| `*.Entities.Tests`, `*.UseCases.Tests`, `MarketData.Tests`, `Gateway.Tests` | Unit, FsCheck properties for pricing maths, `FakeTimeProvider` for time |
| `Pricing.Grains.Tests` | Orleans `TestCluster` with two silos, including silo failure |
| `Messaging.ContractTests` | Same contract against real NATS, Redpanda and Dapr (Testcontainers) |
| `Instruments.Api.IntegrationTests` | `WebApplicationFactory`, Postgres, NATS, signed JWTs, outbox end to end |
| `Architecture.Tests` | ArchUnitNET dependency and naming rules |
| `Concurrency.Tests` | Coyote systematic interleaving exploration |
| `web` | Vitest, Stryker JS |

Never use `Thread.Sleep` or fixed delays to wait for a condition: wait for the condition with a timeout. Always pass `TestContext.Current.CancellationToken`.

## Security and supply chain

- APIs validate JWT issuer, audience and lifetime; fallback policy denies anonymous access; scopes are endpoint policies documented in OpenAPI.
- Gateway is a BFF: tokens never reach the browser; `__Host-` cookie, `SameSite=Strict`, anti-forgery header `X-CSRF: 1` on `/api` calls.
- NuGet: audit of transitive packages fails the build, lock files with locked restore in CI, package source mapping, repository signature required (`nuget.config`).
- npm: `npm ci --ignore-scripts --engine-strict`, `npm audit signatures`, zero moderate vulnerability in production dependencies.
- CI: OSV-Scanner, gitleaks, Semgrep, Trivy for images and rendered manifests, CycloneDX SBOM, cosign keyless signature and SBOM attestation; Kyverno policy can require signed images.
- Containers are chiseled, non-root, read-only root filesystem, all capabilities dropped.

## Pitfalls already handled — keep them handled

- Configuration binding appends to pre-filled collections: options keep empty arrays and expose `Effective…` defaults.
- Liveness probes never check dependencies (`/alive`); readiness does (`/health`).
- Database migrations run once in a Helm pre-upgrade Job with the owner role; runtime pods use a DML-only role; migrations are expand/contract.
- Each service owns its database and its own schema (`instruments`, `pricing_parameters`); nothing lives in `public`.
- Executable prices are `decimal` end to end; never convert a price through `double` (since .NET 11 the conversion is exact and exposes binary noise).
- Orleans grains never block; `OptionChainGrain` is reentrant and mutates state only synchronously between awaits.
- Market data is conflated at every stage; queues never hold obsolete prices.
- Large Object Heap: keep per-revaluation messages small; measure with benchmarks.
- Every outbound HTTP call carries a `User-Agent` (set in ServiceDefaults); some venues (FRED) silently drop requests without one.
- External market sources degrade to "missing market data", never to a 500.
- Never inject a scoped service (OpenFeature `IFeatureClient`) into a singleton; each host has a composition test that builds the container with Development validation.
- Exceptions crossing an Orleans call must be serializable: translate third-party exceptions (`RpcException`) at the adapter boundary.
- The trader wire contract serializes enums as strings (`"Snapshot"`, `"Delta"`); the desk compares strings.
- Every rendered namespaced resource carries an explicit namespace (subcharts too, e.g. `nats.namespaceOverride`); releases whose agents need the host carry the Helmfile label `podSecurity: privileged`.
- Argo CD turns Helm `pre-install` hooks into `PreSync`, which runs before the operators exist: migrations carry `argocd.argoproj.io/hook: Sync` in wave 1, poolers wave 1, services wave 2.
- Argo CD delivers pre-rendered manifests (`eng/render-deployment.sh`), one application per Helmfile release with `retry.refresh: true`; never render the whole Helmfile inside the cluster (it re-adds every chart repository on each render and saturates a workstation).
- Run `mise run platform:verify` before any deployment; when something does not converge, read the pods' logs and events (`eng/follow-platform-delivery.sh` prints them) instead of waiting for a status.
- CloudNativePG creates managed roles after bootstrap: `postInitApplicationSQL` creates the runtime role before granting it anything. PgBouncer caches credentials read by `auth_query`; poolers start after the database is healthy.
- CloudNativePG labels pooler pods `cnpg.io/poolerName`, not `app.kubernetes.io/name`: network policies select them by that label.
- The workstation cluster enforces Pod Security `baseline`; only namespaces whose agents need the host (`local-path-storage`, `monitoring`, `chaos-mesh`, `capd-system`) are `privileged`.
- macOS `tar` adds AppleDouble `._*` files that chart globs pick up: archive with `COPYFILE_DISABLE=1` and exclude `._*`; `.helmignore` ignores them.
- A 16 GB workstation cannot run the full stack: keep the `workstation` profile light (`logsAndTraces`, `chaosExperiments` off, one Keycloak) and check memory pressure before blaming the code.
- gRPC client-side load balancing (`dns:///` addresses in Kubernetes) needs a bare `SocketsHttpHandler`: internal clients use one long-lived `GrpcChannel` with call credentials and a gRPC retry policy (`AddInternalServiceClient`), never the HttpClient factory pipeline of ServiceDefaults; `tests/Pricing.Adapters.Tests` builds both address kinds.
- Keycloak is a JVM: probes need `timeoutSeconds: 5`, otherwise a pause under load gets it killed.
- Test projects are discovered by Dagger from their name: `*.Tests` are unit tests, `*.IntegrationTests` and `*.ContractTests` need containers; a new test project needs no CI change.
- Before claiming the local environment works, run `eng/smoke-test-local.sh` and `node eng/watch-option-chain.mjs`.
