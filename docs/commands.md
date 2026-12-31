# Command reference

Commands run from the repository root unless stated otherwise. Tools come from `mise.toml`; inside the project folder mise puts them on the `PATH` (use `mise exec -- <tool>` from a shell where mise is not activated).

## mise tasks

| Task | What it does |
|---|---|
| `mise run dev` | Whole platform with Aspire: services as processes, dependencies in Podman containers, desk on https://localhost:5173 |
| `mise run tooling:status` | Which workstation tools are installed and by whom |
| `mise run platform:verify` | Render every environment twice and check schemas, namespaces, Pod Security, network policy selectors, Argo CD ordering and render reproducibility |
| `mise run platform:check-delivery` | On the running workstation platform: sign the trader in, call the APIs and watch the nearest BTC expiry stream on a fresh spot; every delivery ends with it |
| `mise run platform:create` | Podman machine, Cluster API management cluster, workload cluster, Argo CD and the whole platform; safe to rerun |
| `mise run platform:update` | Deliver what changed: rebuild only images whose content changed, pause the nodes only if the machine lacks memory, restart only changed services |
| `mise run platform:sync` | Republish `deploy/` and the cluster definitions without rebuilding images, then follow the delivery |
| `mise run platform:open` | Expose the gateway on https://pricing.localtest.me:8443 and print URLs and credentials |
| `mise run platform:stop` | Stop the Kubernetes platform without destroying it |
| `mise run platform:start` | Start the machine, the registry and the nodes on their recorded addresses |
| `mise run platform:clock` | Resynchronise the machine clock when it drifted (the machine freezes while the Mac sleeps) |
| `mise run platform:monitoring on\|off` | Turn Prometheus, Grafana and the OpenTelemetry collector on or off, then deliver |
| `mise run platform:profiling on\|off` | Turn continuous profiling on or off (Pyroscope server, profiler attached to every JIT .NET service), then deliver |
| `mise run platform:assistant on\|off` | Turn the desk assistant over a simulated model on or off, watching the desk; no key and no billed call; then deliver |
| `PRICING_ALLOW_UNCOMMITTED=1 mise run platform:update` | Deliver a working tree that has uncommitted changes; without it, every delivering task refuses and lists them |
| `mise run platform:hubble on\|off\|observe\|ui` | Cilium Hubble on demand: Cluster API renders the Cilium values again from the `pricing.platform/hubble` label of the cluster; `observe` follows the flows of the `pricing` namespace (extra `hubble observe` flags allowed), `ui` serves the Hubble UI on http://localhost:12000 |
| `mise run platform:resize` | Give the machine `PRICING_MACHINE_MEMORY_MB` (12288 by default), restarting the platform |
| `mise run platform:k9s` | k9s on the cluster, namespace `pricing` |
| `mise run platform:destroy` | Delete the clusters, the local registry and the Podman machine |
| `mise run workstation:clean` | Cap the Dagger cache at 15 GB, keep the two latest image builds, prune unused images, hand freed disk back to macOS |
| `mise run desk:e2e` | Playwright end-to-end tests of the deployed desk (`DESK_URL=…` to target the workstation or Aspire) |
| `mise run platform:footprint [--record]` | CPU and memory at rest of each platform container for a minute, failing above `deploy/footprint-budget.json` (+15 % + 16 MiB, CPU ×1.5 + 0.05 core); `--record` writes a new budget |
| `mise run desk:load [traders] [seconds]` | k6 load test of the deployed desk: distinct traders (`load-trader-001`…`200`) sign in, stream chains and request prices, ramped over 60 s then held (50 for 120 s by default); fails above `web/load/load-budget.json` |
| `mise run desk:load-backtests [traders] [seconds]` | The same load, one more trader (`load-trader-200`) running one backtest after another during its second half; the prices of the clients stay within the same budget in both halves, which are printed side by side (50 for 240 s by default, at most 199) |
| `mise run desk:load-assistant [traders] [seconds]` | The same load, ten more traders (`load-trader-191`…`200`) using the assistant during its second half: a look at the desk then a question, at the pace of the cockpit; refused unless the model of the platform is simulated (50 for 240 s by default, at most 190) |
| `mise run ci:integration [Project]` | Container-backed test projects in Dagger against a Docker engine started inside Dagger, as CI does |
| `mise run code:inspect [--record]` | InspectCode (the engine of Rider) over the solution, failing when a rule exceeds `eng/code-inspection-baseline.json`; `--record` lowers the baseline |
| `mise run code:clean` | `dotnet format`, Biome and knip fixes, then `code:inspect` |
| `mise run objectives:generate` | Writes the rules of the service objectives again from `deploy/observability/service-objectives.yaml` (Sloth) |

## .NET

```bash
dotnet build PricingDemo.slnx
dotnet test PricingDemo.slnx
dotnet test tests/Pricing.Entities.Tests -- --filter-method "*Put_call*"
dotnet test tests/Concurrency.Tests                        # Coyote exploration, strict mode
dotnet run --project src/Platform/AppHost -- --Messaging:Transport=Redpanda
dotnet run --project src/Platform/AppHost -- --Messaging:Transport=RabbitMq
dotnet format PricingDemo.slnx --verify-no-changes         # whitespace, style, import order, analyzers
dotnet jb inspectcode PricingDemo.slnx --no-build --severity=WARNING --format=Sarif --output=.local/inspection/report.sarif
node eng/addMigrationCommand.ts Instruments <MigrationName>
DESK_URL=https://… node eng/apiConformanceCommand.ts   # ask the APIs generated requests against their documents; it writes random values, only on a platform it may spoil
mise run desk:api-types   # regenerate the types of the REST answers from api/
UPDATE_DESK_WIRE=1 dotnet test tests/Gateway.Tests -- --filter-class "*DeskWireTypesTests"   # regenerate the desk wire types
```

### Mutation testing

```bash
cd tests/Pricing.Entities.Tests && dotnet stryker --project Pricing.Entities.csproj --test-runner mtp --break-at 80
```

Mutation targets of the pipeline: `Quoting.Entities`, `Positions.Entities`, `Positions.UseCases`, `Pricing.Entities`, `Pricing.UseCases`, `MarketData.Entities`, `MarketData.UseCases`, `Instruments.UseCases`, `PricingParameters.UseCases`.

### Benchmarks

```bash
dotnet run -c Release --project benchmarks/Pricing.Benchmarks -- --filter "*" --job short
dotnet run -c Release --project benchmarks/Pricing.Benchmarks -- --filter "*CalibrateSmileOfTheChain*" --job short
node eng/benchmarkBudgetCommand.ts            # from the repository root, after a run: compare BenchmarkDotNet.Artifacts/results with benchmarks/allocation-budget.json
node eng/benchmarkBudgetCommand.ts --record   # record, and say why
```

| Benchmark class | Measures |
|---|---|
| `OptionChainRevaluationBenchmarks` | Valuation, implied volatilities, smile calibration, revaluation and published update at 50, 500 and 2,000 strikes |
| `TraderBoardWireBenchmarks` | Gateway board, per-trader deltas and MessagePack payload at 500 strikes |
| `CompositeSpotBenchmarks` | A/B arbitration and composite spot in the engine |
| `OptionQuoteConflationBenchmarks` | Option quote conflation in the feeder |
| `VenueOptionTickerParsingBenchmarks` | Parsing of venue option tickers |
| `IntegrationEventSerializationBenchmarks` | JSON (reflection and source-generated) and MessagePack for market data messages |

## Desk (`web/`)

```bash
cd web
npm ci --ignore-scripts --engine-strict
npm run dev              # Vite, normally started by Aspire
npm test                 # Vitest: unit, components, desk integration, axe, theme contrast, clock reads
npm run test:browser     # Vitest in Chromium and WebKit: the chain grid, the referential, the settings of the assistant, the shared hub worker, Trusted Types
npm run lint             # Biome, warnings are errors
npm run knip             # unused files, exports and dependencies
npm run build            # tsc then Vite
npm run bundle:budget    # startup JavaScript and largest lazy chunk against bundle-budget.json
npm run test:mutation    # Stryker JS, incremental (reports/stryker-incremental.json)
npm run test:e2e         # Playwright, DESK_URL selects the target
```

## Dagger

```bash
dagger call checks --docker-socket=/var/run/docker.sock
dagger call checks --docker-socket=/var/run/docker.sock --contract-baseline=<base branch directory>
dagger call helm-install-test
dagger call publish-signed-images --registry=... --username=... --password=env:REGISTRY_PASSWORD --tag=... --identity-token=env:SIGSTORE_ID_TOKEN
dagger call release --registry=... --username=... --password=env:REGISTRY_PASSWORD --version=1.2.0 --identity-token=env:SIGSTORE_ID_TOKEN --docker-socket=/var/run/docker.sock
```

On the workstation the engine runs in the Podman machine:

```bash
DOCKER_HOST="unix://$(podman machine inspect pricing --format '{{.ConnectionInfo.PodmanSocket.Path}}')" mise exec -- dagger call web-checks
```

| Function | Content | In `checks` |
|---|---|---|
| `build` | Release build of the solution | yes |
| `unit-tests` | Every `*.Tests` project discovered by name | yes |
| `grain-tests` | Orleans `TestCluster` tests | yes |
| `concurrency-tests` | Coyote suite (rewritten assemblies) | yes |
| `integration-tests` | `*.IntegrationTests` and `*.ContractTests` with Testcontainers | yes |
| `migrations-match-the-model` | `dotnet ef migrations has-pending-model-changes` per database | yes |
| `mutation-tests` | Stryker.NET on the mutation targets, break at 80 | yes |
| `benchmarks` | BenchmarkDotNet reports | via the budget |
| `benchmark-allocation-budget` | Allocations against `benchmarks/allocation-budget.json` (+10 % + 64 B) | yes |
| `code-format` | `dotnet format --verify-no-changes` | yes |
| `code-inspection` | InspectCode against `eng/code-inspection-baseline.json` | yes |
| `open-api-lint` | Spectral on the generated OpenAPI documents | yes |
| `migrations-hold-no-long-lock` | Squawk on the SQL of the migrations the base branch does not have (pull requests) | yes |
| `open-api-breaking-changes` | oasdiff against the base branch (pull requests) | yes |
| `proto-lint`, `proto-breaking-changes` | buf | yes |
| `message-breaking-changes` | The messages of the topics (`api/messages.json`) against the base branch (pull requests) | yes |
| `helm-lint`, `helm-unit-tests` | Helm lint and kubeconform, helm-unittest | yes |
| `supporting-charts-checks` | Helm lint, kubeconform and helm-unittest of the Azure cluster, foundations and monitoring charts, of the cluster baseline and of the release promotion | yes |
| `managed-database-roles` | Creates the owner and runtime roles of a managed database twice on a real PostgreSQL, then checks what each may do | yes |
| `deployment-checks` | `platform:verify` in a container | yes |
| `web-checks` | Biome, knip, Vitest (jsdom, then `desk-in-real-browsers` in Chromium and WebKit), build, bundle budget | yes |
| `web-mutation-tests` | Stryker JS, break at 80 | yes |
| `web-security-headers` | Runs the desk image and checks its security headers | yes |
| `scan-images` | Trivy on every image | yes |
| `dependency-audit` | NuGet and npm audits, OSV-Scanner | yes |
| `secret-scan` | gitleaks | yes |
| `static-analysis` | Semgrep | yes |
| `workflow-syntax` | actionlint on the GitHub workflows, with shellcheck on their scripts | yes |
| `workflow-security` | zizmor on the GitHub workflows, from medium severity | yes |
| `kubernetes-config-scan` | Trivy configuration scan of the rendered manifests | yes |
| `helm-install-test` | Ephemeral k3s, full Helmfile, `helm test` | no |
| `service-images`, `web-image`, `keycloak-image` | Container images | — |
| `software-bills-of-materials` | CycloneDX SBOM per image (Syft) | no |
| `publish`, `publish-signed-images` | Push, cosign keyless signature, SBOM and SLSA provenance attestations (`--invocation-id` names the CI run) | no |
| `provenance-predicates --registry=… --tag=…` | SLSA v1 provenance predicate of every published image, without publishing | no |
| `publish-helm-charts` | Signed OCI charts | no |
| `release` | Every check, installation test, publication | no |

## Engineering scripts (`eng/`)

| Script | Purpose |
|---|---|
| `workstation-tooling.sh install\|status\|uninstall` | Workstation tools |
| `createWorkstationPlatformCommand.ts` | Behind `platform:create`, `platform:update` and `platform:sync` |
| `startWorkstationPlatformCommand.ts`, `stopWorkstationPlatformCommand.ts`, `destroyWorkstationPlatformCommand.ts` | Platform lifecycle |
| `openWorkstationPlatformCommand.ts` | Gateway relay, URLs and credentials |
| `resizeWorkstationMachineCommand.ts`, `workstationClock.ts`, `workstationNodes.ts` | Machine memory, clock, node addresses |
| `chooseWorkstationComponentCommand.ts` | Monitoring on or off |
| `cleanWorkstationCommand.ts` | Disk cleaning |
| `renderDeploymentCommand.ts`, `verifyDeploymentCommand.ts`, `deploymentChecks.ts`, `platformApplications.ts`, `platformDelivery.ts`, `followPlatformDeliveryCommand.ts` | Rendering, verification and Argo CD delivery |
| `imageFingerprints.ts` | Content-addressed image tags |
| `deployLocalCommand.ts`, `destroyLocalCommand.ts` | Deployment on an existing cluster |
| `smokeTestLocalCommand.ts`, `watchOptionChainCommand.ts` | Smoke test and live chain watcher |
| `loadTestDeskCommand.ts` | Desk load test: k6 (`web/load`) plus CPU and memory of the gateway and the silo |
| `podRecoveryCommand.ts` | Loses each part of a platform in turn and measures how long a trader sees no price; it kills pods, so `DESK_URL` and `KUBE_CONTEXT` are always given |
| `databaseRestoreCommand.ts` | Restores the databases of a platform beside it from their backups and compares every table; it stops the services, so `KUBE_CONTEXT` and `RESTORED_DATABASES_MANIFEST` are always given |
| `chaosTestCommand.ts` | Chaos experiments against a deployed desk (`CHAOS_EXPIRY`, `CHAOS_UNDERLYING`) |
| `cleanCodeCommand.ts` | Automatic fixes; the inspection ratchet is `mise run code:inspect` (`ci/src/codeInspection.ts`) |
| `benchmarkBudgetCommand.ts` | Allocation budget |
| `addMigrationCommand.ts` | EF Core migration without generated comments |

Python scripts have their tests next to them (`*_test.py`), run in Dagger with pytest.

## Helm and Kubernetes

```bash
helm template pricing deploy/helm/pricing-platform --set messaging.transport=Redpanda --set brokers.nats=false --set brokers.redpanda=true
docker run --rm -v "$PWD/deploy/helm/pricing-platform:/apps" helmunittest/helm-unittest -f 'tests/*_test.yaml' .
helm -n pricing test pricing-platform --logs
kubectl -n pricing get pods
kubectl -n pricing logs deploy/pricing-silo -f
kubectl -n pricing get clusters.postgresql.cnpg.io
kubectl -n argocd get applications
```
