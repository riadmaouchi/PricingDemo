# Running the platform

## Prerequisites

Every workstation tool is installed, checked and removed by one idempotent script:

```bash
eng/workstation-tooling.sh install     # installs what is missing, leaves the rest untouched
eng/workstation-tooling.sh status      # tool, version and who installed it
eng/workstation-tooling.sh uninstall   # removes only what the script installed
```

| Tool | Role | Source of truth |
|---|---|---|
| [mise](https://mise.jdx.dev) | Installs and activates the project tools, runs the `mise run …` tasks | Official binary checked by SHA-256 in the script |
| Podman | Linux virtual machine and containers (instead of Docker Desktop) | Homebrew, apt or dnf |
| .NET SDK 11.0.101, Node.js 26.15 | Build, tests, Aspire, desk | `mise.toml` and `mise.lock` |
| kind, clusterctl, kubectl, helm, helmfile, oras, k9s, kubeconform | Kubernetes platform and delivery | `mise.toml` and `mise.lock` |
| uv, Dagger 0.21 | Python checks, CI | `mise.toml` and `mise.lock` |
| JetBrains InspectCode, Stryker.NET, Coyote, dotnet-ef | .NET tools | `dotnet-tools.json` |

Versions are pinned in `mise.toml`; `mise.lock` records the URL and checksum of every binary for macOS and Linux on arm64 and x64, so two workstations get exactly the same tools. Never install a tool by hand or with Homebrew in a script.

Inside the project folder mise activates these tools and sets `KUBECONFIG` to the local cluster (`eval "$(mise activate zsh)"` in `~/.zshrc`).

Once per workstation, trust the HTTPS development certificate (internal calls in development use HTTPS: silo gRPC, gateway YARP, Keycloak):

```bash
dotnet dev-certs https --trust
```

### On Windows

Windows runs the Linux workstation inside WSL 2 (plan [windows-workstation-plan-2026-12-15](https://github.com/riadmaouchi/PricingDemo/blob/1dfc8d0780dc7daad72133fd4dacca093e16f7d0/docs/windows-workstation-plan-2026-12-15.md)). Once per machine, from an elevated terminal:

```powershell
winget configure --file deploy/workstation/windows.winget.yaml
```

It enables WSL 2 and installs Ubuntu 24.04. Open Ubuntu, clone the repository in the Linux file system (`~/workspaces`, never `/mnt/c`), then run `eng/workstation-tooling.sh install` there. On WSL the script also:
- turns systemd on (it asks for `wsl --shutdown` once);
- writes `%UserProfile%\.wslconfig` (12 GB, mirrored networking so the Windows browser reaches the desk on `localhost`, sparse disk);
- starts the rootful Podman socket;
- trusts the development certificate in the Windows user store.

Every `mise run …` command then works as on a Mac.

In Rider, after pulling new projects, use **File → Reload All from Disk**: otherwise the editor reports false unnecessary usings (`IDE0005`) on namespaces of projects it has not loaded yet; the build is not affected. Naming and severities come from `.editorconfig`, shared by Rider, the build and InspectCode.

## Choosing a mode

```mermaid
flowchart TD
    start{What do you need?}
    start -- write and debug code --> aspire[Aspire<br/>mise run dev]
    start -- another message transport --> transport[Aspire with --Messaging:Transport=Redpanda or Dapr]
    start -- validate a real deployment --> station[Kubernetes on the workstation<br/>mise run platform:create]
    start -- deploy on a cluster you already have --> existing[node eng/deployLocalCommand.ts]
    start -- staging or production --> gitops[Argo CD ApplicationSet]
```

| Mode | Memory | Start time | What runs |
|---|---|---|---|
| Aspire | about 4 GB | about one minute | Services as processes, dependencies as Podman containers, desk with Vite |
| Kubernetes on the workstation | 12 GB virtual machine | first creation builds every image and the cluster; a delivery of changed services took 241 s on 2026-11-29 | Cluster API cluster, Argo CD, CloudNativePG, Envoy Gateway, External Secrets, cert-manager, the platform |
| Existing cluster | depends on the cluster | image builds plus one Helmfile apply | Helmfile applied directly, no Cluster API nor Argo CD |
| GitOps environments | sized per environment | continuous | Argo CD renders the same Helmfile per branch |

On a 16 GB Mac, run one mode at a time: stop the Kubernetes platform before working with Aspire (`mise run platform:stop`), and close memory-hungry applications before a delivery (see [operations.md](operations.md#workstation-sizing)).

---

## Mode 1 — Aspire (daily work)

```bash
mise run platform:stop    # only if the Kubernetes platform runs: frees the machine without destroying it
mise run dev              # dotnet run --project src/Platform/AppHost
```

Aspire starts PostgreSQL with pgweb, Valkey for Orleans membership, Keycloak with the imported realm and the desk roles reconciliation, flagd, the message broker, the five services (two feeders, two Orleans silos, two gateways) and the desk with Vite. The terminal prints the link of the Aspire dashboard (logs, traces, metrics).

### Message transports

```bash
dotnet run --project src/Platform/AppHost                                     # NATS JetStream (default)
dotnet run --project src/Platform/AppHost -- --Messaging:Transport=Redpanda   # Redpanda (Kafka API)
dotnet run --project src/Platform/AppHost -- --Messaging:Transport=RabbitMq   # RabbitMQ, management page linked in the dashboard (guest / guest)
dotnet run --project src/Platform/AppHost -- --Messaging:Transport=Dapr       # Dapr sidecars, needs `dapr init --slim`
```

The value reaches every service through the AppHost; application code never changes.

### URLs and accounts

| Service | URL | Access |
|---|---|---|
| Aspire dashboard | printed at start | link with a token |
| Desk | https://localhost:5173 | `trader` / `trader` (roles `client` and `trader`), `client` / `client` (role `client`) |
| Keycloak admin | http://localhost:8080/admin | `admin`, password of the `keycloak-password` parameter in the dashboard |
| Instruments API (Scalar) | `https://localhost:<port>/scalar/v1` | port in the dashboard |
| Pricing parameters API (Scalar) | `https://localhost:<port>/scalar/v1` | port in the dashboard |
| Positions API (Scalar) | `https://localhost:<port>/scalar/v1` | port in the dashboard |
| pgweb | link in the dashboard | — |
| RedisInsight (Orleans membership and desk state) | link in the dashboard, with `mise run dev:tools` only | — |
| Redpanda Console | link in the dashboard, with `mise run dev:tools` and `--Messaging:Transport=Redpanda` | — |
| NUI (NATS) | link in the dashboard, with `mise run dev:tools` and the NATS transport; add the connection `nats://messaging:4222` once | — |

`mise run dev:tools` (`--Tools:Testing=true`, `TestingTools` in the AppHost) adds the testing tools, off by default so that a plain `mise run dev` stays light.

`mise run dev:simulated` (`--Market:Simulated=true`) runs the platform on a simulated market and reaches no venue: Instruments lists the chains of the simulated venue (`Catalogs:Simulated:Enabled`), the feeders publish its simulated spot and option quotes (`MarketData:Sources` = `Simulated`), and calibration reads fixed volatilities and rate (`MarketSources:Simulated:Enabled`: BTC 55 %, ETH 70 %, rate 4 %). The same day always lists the same BTC and ETH chains, and the simulated spot is a function of the instant: it wanders around 60,000 (BTC) and 3,000 (ETH), typically by a quarter of a percent and within 3 %, so the strike at the money is the same from one run to the next, and the two feeders of a pair publish the same quote for the same instant. End-to-end tests choose the first expiry at least three days ahead (`chooseTheTestExpiry`) instead of a calendar date.

`mise run dev:token-network` (`--Market:Simulated=true --TokenLedger:OnATestNetwork=true`) copies the desk token on a local test blockchain (Anvil, in a container that starts from nothing each time). `GET /v1/reserve/network` of the token ledger compares the two. No real money, no account to open.

`mise run dev:assistant` (`--TraderAgent:SimulatesTheModel=true`) offers the desk assistant over a simulated model, on the live market: open the panel "Assistant" beside the chain and name a tool with its arguments, for example `describe_spot {"underlyingSymbol":"BTC"}`; any other question lists the tools. The desk is really read and an approved action really runs. No key and no billed call. Its end-to-end scenarios run there with `SIMULATED_ASSISTANT=1 mise run desk:e2e`; without that variable they are skipped outside CI, since a real model would be billed.

On the workstation cluster, `testingTools.enabled: true` in the values of the environment deploys one read-only pgweb per database (`pgweb-instruments`, `pgweb-pricing-parameters`, `pgweb-positions`, `pgweb-request-history`, `pgweb-market-news`, `pgweb-token-ledger`), connected with the owner secret of its CloudNativePG cluster and admitted by the network policy of that database only; open one with `kubectl -n pricing port-forward svc/pgweb-positions 8081` and `http://localhost:8081`. The same switch deploys RedisInsight with both Valkeys already declared (`orleans-membership`, `desk-state`; `kubectl -n pricing port-forward svc/redisinsight 5540`) and, when the platform runs Redpanda, Redpanda Console on the broker (`svc/redpanda-console 8080`); each is admitted by the network policy of its store only. NATS keeps `nats-box` (`nats.natsBox.enabled`), since every NATS client needs its own user. Off by default, never in staging nor production.

The local desk is served over HTTPS with the Aspire development certificate: Safari refuses `Secure` and `__Host-` cookies on `http://localhost`.

---

## Mode 2 — Kubernetes on the workstation (Cluster API and Argo CD on Podman)

```bash
mise run platform:verify    # render and check every environment, no cluster needed (about 2 minutes)
mise run platform:create    # create or update everything, safe to run again
mise run platform:open      # expose the gateway, print URLs and passwords
```

### How the cluster is built

The cluster is not created by hand: it is declared and reconciled by operators.

```mermaid
sequenceDiagram
    autonumber
    participant S as createWorkstationPlatformCommand.ts
    participant P as Podman machine pricing
    participant K as Temporary kind cluster
    participant W as Workload cluster pricing
    participant R as pricing-registry
    participant A as Argo CD

    S->>P: create (rootful, 8 vCPU, 12 GB, 60 GB) if missing
    S->>K: install Cluster API core, Docker provider (CAPD), Helm addon provider (CAAPH)
    K->>W: ClusterClass + Cluster: 1 control plane, 1 worker, Pod Security baseline, registry mirror
    K->>W: HelmChartProxy: Cilium, Argo CD, ClusterResourceSet: local-path storage
    S->>W: clusterctl move (pivot): the cluster now manages itself
    S->>K: delete
    S->>R: build images whose content changed (tag c-<content digest>)
    S->>R: Helmfile pre-renders every release, push the manifests as an OCI artifact
    S->>A: one Application per Helmfile release, synced on the artifact digest
    A->>W: apply each release in its namespace (waves: databases, migrations and poolers, services)
```

| Step | Detail |
|---|---|
| Machine | Dedicated Podman machine `pricing`, rootful, 8 vCPU, 12 GB, 60 GB disk; refused under 35 GB of free disk (`PRICING_REQUIRED_FREE_GIGABYTES`) |
| Cluster | `deploy/cluster-api/`: Kubernetes 1.37, one control plane and one worker, Pod Security `baseline` cluster-wide, containerd mirror to the local registry; the same `Cluster` targets a cloud by changing the infrastructure provider |
| Pivot | `clusterctl move` hands Cluster API to the workload cluster itself: a node that disappears is recreated; later runs detect it and only reapply definitions |
| Images | Tagged by content (`c-<digest of the project, its references and shared build files>`, `eng/imageFingerprints.ts`): an image already in the registry is not rebuilt, and only changed services restart |
| Manifests | Pre-rendered by Helmfile per release (`eng/renderDeploymentCommand.ts`, about 20 s), the exact manifests `platform:verify` checked, pushed as an OCI artifact with oras |
| Argo CD | One application per Helmfile release, generated from `helmfile list` (`eng/platformApplications.ts`); no Helm, Helmfile or plugin inside the cluster; `retry.refresh` restarts each attempt on the latest revision |
| Order | Within `pricing-platform`: PostgreSQL clusters in wave 0, migrations and PgBouncer poolers in wave 1 (jobs named after a digest of their inputs, run only when they change), services in wave 2 |
| Follow-up | `eng/followPlatformDeliveryCommand.ts` prints every minute the applications not yet delivered with their message and the stuck pods with their reason |

### Lifecycle

```bash
mise run platform:update        # deliver what changed: rebuild changed images only, restart changed services only
mise run platform:sync          # republish deploy/ and the cluster definitions without rebuilding images
mise run platform:stop          # stop the nodes without destroying anything
mise run platform:start         # start the machine, the registry and the nodes on their recorded addresses
mise run platform:clock         # resynchronise the machine clock after the Mac slept
mise run platform:monitoring on # turn Prometheus, Grafana and the OpenTelemetry collector on (off by default)
mise run platform:resize        # apply PRICING_MACHINE_MEMORY_MB to the machine and restart the platform
mise run platform:k9s           # k9s on the cluster, namespace pricing
mise run workstation:clean      # cap the Dagger cache, prune old images, hand free space back to macOS
mise run platform:destroy       # delete the clusters, the registry and the machine
```

A delivery is complete only when every Argo CD application is synced on the exact digest of the published artifact; one delivery runs at a time (`.local/delivery.lock`); each stage prints its duration.

Nodes must restart on their recorded IP addresses (`.local/node-addresses`): the node image regenerates the API server certificate when its address changes, which fails on a Cluster API node. `platform:start` and `platform:create` take care of it.

### Light workstation profile

A 16 GB Mac cannot run the full stack. The `workstation` environment ([`deploy/environments/workstation.yaml`](../deploy/environments/workstation.yaml)) turns off:

| Value | Effect | To turn back on |
|---|---|---|
| `logsAndTraces: false` | No Loki, Tempo nor node agent; the collector exports metrics only | `logsAndTraces: true` |
| `chaosExperiments: false` | No Chaos Mesh | `chaosExperiments: true` |
| `lightweight: true` | One replica per service, one Keycloak, NATS without clustering, smaller resources | `lightweight: false` |
| `components.monitoring: false` | No Prometheus, Grafana nor collector until `mise run platform:monitoring on` | `platform:monitoring on` |
| `gatewayServiceType: NodePort` | The desk is reached through the `pricing-gateway-proxy` relay on `127.0.0.1:8443` | `LoadBalancer` |

### URLs and accounts

`localtest.me` resolves to `127.0.0.1`: no `hosts` file change. The certificate is self-signed.

| Service | URL | Access |
|---|---|---|
| Desk | https://pricing.localtest.me:8443 | `trader` / `trader` (password change asked at first sign-in), `trader-webkit` for the WebKit end-to-end tests |
| Keycloak | https://identity.pricing.localtest.me:8443/admin | `platform-admin`, password read with the command that `platform:open` prints |
| Grafana (monitoring on) | https://grafana.pricing.localtest.me:8443 | `admin`, password printed by `platform:open` |
| Argo CD | `kubectl -n argocd port-forward service/argo-cd-argocd-server 8081:80`, then http://localhost:8081 | `admin`, password printed by `platform:open` |
| Harbor (`harbor: true`) | `kubectl -n harbor port-forward svc/harbor 8081:80` | `admin` |

Kubernetes access: `.local/pricing.kubeconfig`, context `pricing-admin@pricing`, set by mise inside the project folder. Without an activated shell, `mise run platform:k9s` still works.

---

The client site (decision 0030) is served on `client.<publicHost>` by its own gateway in the environments whose `components.clientSite` is true (the workstation, `local`, staging and production; the DNS record of that host and its place in the certificate come with it): on the workstation `https://client.pricing.localtest.me:8443/client.html`, account `client` / `client`, one replica of the client gateway in the light profile. Under Aspire it is the page `/client.html` of the desk host.

The free exploration (decision 0063) is served on `explore.<publicHost>` by the desk image alone in the environments whose `components.freeExploration` is true, with its DNS record and its place in the certificate. On the workstation open `https://explore.pricing.localtest.me:8443/` once and accept its certificate, otherwise the browser refuses the frame. Under Aspire it is `https://localhost:5175`.

Every view of the cockpit and every section of the client site has its own address (decision 0051): `/chain/BTC/2026-12-25`, `/requests`, `/positions`, `/sheets`, `/parameters`, `/markets`, `/referential`, `/workspaces` on the cockpit; `/trade/BTC/2026-12-25`, `/markets`, `/portfolio`, `/workspaces`, `/activity` on the client site. nginx serves the page of the host on every path, and locally the Vite server of the client site does the same (`DESK_PAGE=client`), so the client site is `https://localhost:5174/`.

## Mode 3 — An existing cluster

```bash
node eng/deployLocalCommand.ts       # build the images, helmfile apply on the current kubeconfig context, environment local
node eng/destroyLocalCommand.ts
```

No Cluster API nor Argo CD: Helmfile applies the releases directly and database migrations run as a Job Helm waits for on the first install, once the database exists, and as a Helm `pre-upgrade` hook afterwards.

---

## Mode 4 — GitOps environments (staging and production)

```bash
cd deploy
helmfile --environment production --selector name=argo-cd apply
kubectl apply -f argocd/pricing-platform-environments.yaml
```

Argo CD renders the same Helmfile through a config management plugin. The `ApplicationSet` declines `staging` (branch `main`) and `production` (branch `release`) with automatic sync and self-heal. Both enable Kyverno (signed images required), Istio ambient mutual TLS, PostgreSQL replicas (2 and 3) and database backups through the CloudNativePG Barman Cloud plugin. Cloud foundations (network, DNS, IAM, registry, backup storage) will be described with OpenTofu or Crossplane, then clusters with Cluster API and the cloud provider.

---

### Propose production with Kargo

Kargo opens the pull request that moves production, once a version has stayed 24 hours on staging ([decision 0101](decisions/0101-kargo-proposes-production-what-staging-has-proven.md)).

1. Set `components.kargo: true` in `deploy/environments/staging.yaml`.
2. Create a GitHub token limited to this repository, allowed to write contents and pull requests.
3. Once the namespace `pricing-releases` exists on the staging cluster, give the token to Kargo. The label tells it what the secret is for:

```bash
kubectl create secret generic git-credentials --namespace pricing-releases \
  --from-literal=repoURL=https://github.com/riadmaouchi/PricingDemo.git \
  --from-literal=username=kargo --from-file=password=<file holding the token>
kubectl label secret git-credentials --namespace pricing-releases kargo.akuity.io/cred-type=git
```

`kubectl get stages,promotions --namespace pricing-releases` shows what it waits for.

### Restore the databases from their backups

Staging and production archive every change of every database, Keycloak included, and take a full copy each night (`components.databaseBackups`). To create the databases again from those backups:

1. In the environment file, set `databaseBackups.restore: true` and a new `databaseBackups.archiveSuffix` (for example `-restored-2027-01-15`). The chart refuses a restore without a new suffix: a restored database never writes over the backups it comes from.
2. Deploy on a cluster whose databases do not exist yet. The setting only applies to a database being created; it changes nothing in one that exists.
3. When the databases were already restored once, also set `databaseBackups.restoreFromArchiveSuffix` to the suffix used that time.
4. Keep `archiveSuffix` afterwards: it names the archive in use.

The backups do not hold the secrets generated inside the cluster. On a new cluster, carry over the OIDC client secrets, otherwise the restored Keycloak expects the previous ones for the gateway. A change made less than a few minutes before the loss may not have been archived yet.

## First session

1. Open the desk and sign in with `trader` / `trader`.
2. Open **Markets** and click **Synchronize**: Deribit, OKX, Bybit and Binance listings are consolidated with their venue listings (symbol, tick sizes, premium currency, multiplier).
3. Click **Calibrate**: DVOL for BTC and ETH, 30-day realised volatility otherwise, FRED 3-month rate.
4. Back in **Option chain**, pick an underlying: the nearest expiry opens and is valued live.
5. The **Parameters** button of the chain shows what the chain is really valued with (volatility source: smile, parameters or forced; carry source: put-call parity, futures, parameters or forced; rate, dividend, forward) and lets a trader force a volatility or a carry, or set the desk marks of the expiry. Every change is a revision with its author; see [operations](operations.md#desk-controls) to bring a chain back to the market.

A fresh database has no chains nor parameters: without these two steps the chain stays on "Connecting to the pricing engine…".

## Verifying a running platform

```bash
node eng/smokeTestLocalCommand.ts                                                                    # Aspire
DESK_URL=https://pricing.localtest.me:8443 COOKIE_JAR=.local/trader.cookies node eng/smokeTestLocalCommand.ts   # workstation
node eng/watchOptionChainCommand.ts https://localhost:5173 "<session cookie>" BTC 2026-12-25 15
DESK_URL=https://pricing.localtest.me:8443 mise run desk:e2e
mise run desk:load 50 120
```

| Check | What it proves |
|---|---|
| `smokeTestLocalCommand.ts` | Signs in like a browser (OIDC redirect, Keycloak form, `form_post`, BFF session), checks that a call without the anti-forgery header is refused and that a call with the trader token succeeds; answers the forced password change (`TRADER_NEW_PASSWORD`) |
| `watchOptionChainCommand.ts` | Counts snapshots and deltas of a live chain, prints the sequence, the spot and its freshness; pass every `__Host-pricing-session` cookie chunk |
| `platform` group (CI) | Installs the whole platform on k3s inside Dagger with the `local` environment (simulated market), runs `helm test`, then the end-to-end tests tagged `@smoke` in Chromium against it, once on a pull request and twice at night (`simulatedPlatformEndToEndTests`; a pull request also plays the scenarios it changes (`changedScenariosOf`), the night every scenario tagged `@nightly`); planned when the desk, the gateway or the chart change |
| Trade journey (`e2e/tradeJourney.spec.ts`, `@smoke`) | Two people, each in a browser of their own (`e2e/people.ts`): a client buys two calls on the client site, and the trader reads that same request, price, fall of the dollar delta and position in the cockpit. Everything is read on the screens, no API is called |
| Desk screens and trades (`e2e/desk.spec.ts`, `clientSite.spec.ts`, `planTargets.spec.ts`, `@nightly` beyond their `@smoke` ones) | The layout of the cockpit at 1280 and 1600 px, the address of each view, the themes and languages, the favourites, the single hub connection, the market and referential views; a client buys an option, a call spread and a calendar, a trader widens, skews, prices by hand and in volatility; the client site on a phone with axe; three keys at most to price a request and three seconds to a first live price |
| Desk controls (`e2e/deskControls.spec.ts`, `@nightly`) | A trader halts the desk and the client loses the price, is refused another one, then gets one again; a client asking beyond the contract limit is told why; a limit rises only once a second trader approves it. The night also checks that a client finds a trade in its activity once the request is archived |
| Desk hedge (`e2e/deskHedge.spec.ts`, `@nightly`) | After a client bought calls, the trader sends the proposed hedge: the delta falls, OKX (told to refuse on the platform of the CI) shows a refused order, its part is sent again and filled elsewhere, and the saving against the best single venue is told |
| Roles, parameters and workspaces (`e2e/roles.spec.ts`, `parameters.spec.ts`, `trustedTypes.spec.ts`, `workspaces.spec.ts`, `@nightly`) | A client sees neither the blotter nor anything to price, and the gateway refuses its change of a parameter; a trader rejects a request with a reason, forces a volatility and marks an expiry, each kept in the history, then goes back to the market; no view writes markup from a string; a workspace is arranged with the mouse and the keyboard, and fits a phone |
| Outages (`e2e/outages.spec.ts`, `@outage`) | Played last each night, since they stop services: every pricing silo is lost while a client holds a live price (the price goes away, comes back on the same request, and the client trades once), then right after a trade (booked once, still read by the trader), and the feeders are stopped (the trader is warned, the client can hit nothing, prices return with the market). Skipped unless `KUBE_CONTEXT` names the platform they may break. When a scenario of the `platform` group fails, its trace, screenshots and videos are in `test-results` of the `reports-platform` artifact |
| Tokens (`e2e/tokens.spec.ts`, `@nightly`) | On a platform where the client holds no token yet: a premium waits for its tokens, one trader records the deposit and asks for the issue, another approves it, the trade is paid and the client reads it settled; the account is frozen by one trader and released by the other. A client who sold puts is called for margin until its pledge is recorded |
| `desk:e2e` | Playwright in Chromium and WebKit: sign-in, live chain, autocomplete, themes, favourites, referential, English, requests for stream, strategies, calendars, blotter, positions, markets, roles, accessibility (axe, three themes), content security policy, rendering budget, one WebSocket per hub |
| `desk:load N S` | k6 (`web/load/deskTraders.ts`): N distinct traders join over 60 s and stay S seconds. Each signs in through Keycloak like a browser, opens its own SignalR MessagePack connections, streams three BTC chains in sessions of 90 s, and one in four requests a price every 10 s, hitting one request in two and cancelling the other. Thresholds of `web/load/load-budget.json` fail the run: sign-in, first snapshot, update gaps, sequence breaks, first quote, acceptance, accepted rate, any failure. CPU and memory of the gateway and the silo are sampled under load; the summary is kept in `.local/load/summary.json` |
| `desk:load-backtests N S` | That a backtest does not slow live quoting: during the second half of the load, `load-trader-200` compares four hedges over a day then four sets of pricing rules over half an hour, without a pause (`web/load/deskBacktests.ts`). First quote, acceptance and update gaps are measured apart in each half (`phase` tag), each against the budget; a backtest that fails, or none at all, fails the run. The backtests are summed up in `.local/load/backtests.json` |
| `desk:load-assistant N S` | That the assistant does not slow live quoting: during the second half of the load, ten traders each have it look at the desk then answer a question, every 15 s (`web/load/deskAssistant.ts`), compared and held to the budget as beside backtests. `mise run platform:assistant on` first. No load ever reaches a billed model: the command reads the deployment, and the script asks one question first and stops unless the simulated model answers. What it measures is the cost of the assistant to the desk (readings, `desk-state`, gateway), not the time a real model takes. The summary is in `.local/load/assistant.json` |

### Desk assistant (Model Context Protocol)

The gateway serves a read-only MCP endpoint at `https://pricing.localtest.me:8443/mcp` (Aspire: `https://localhost:5173/mcp`). Point any MCP client that supports OAuth at it with the client id `desk-assistant`; it discovers Keycloak from the protected resource metadata, opens the sign-in page, and needs a trader account. Tools: `describe_venues`, `describe_option_chain` (strikes around the forward with greeks, quotes and implied volatilities), `describe_desk_quoting`, `describe_volatility_surface` (the shadow eSSVI slices and how each model fits the bid-ask spread, with smile crossings and executable calendar arbitrages) `surface_volatility_at` (volatilities on that surface for any expiry date, listed or not, at strikes given as a ratio to the forward) and `value_unlisted_option` (value and greeks of an option no venue lists, on that surface between the listed expiries at the interpolated futures carry, refused by name when the surface leaves the spreads; decision 0031). See [ADR 0011](decisions/0011-desk-model-context-in-the-gateway.md).

`NODE_TLS_REJECT_UNAUTHORIZED=0` accepts the self-signed workstation certificate for the Node scripts, and `insecureSkipTLSVerify` for k6, never elsewhere. The load test traders exist only where development accounts do (`identity.loadTestTraders`, 200 in `local` and `workstation`). The same test runs in Dagger against any desk: `dagger call desk-load --desk-url=https://… --traders=50`.

## API contracts

| Contract | Location |
|---|---|
| OpenAPI Instruments | `api/instruments-api.json` |
| OpenAPI Pricing parameters | `api/pricing-parameters-api.json` |
| OpenAPI Positions | `api/positions-api.json` |
| OpenAPI Token ledger | `api/token-ledger-api.json` |
| OpenAPI Request history | `api/request-history-api.json` |
| OpenAPI [Client API](client-api.md) | `api/client-api.json`, served at `/v1/openapi.json` of the client site |
| OpenAPI Market news | `api/market-news-api.json` |
| OpenAPI Trader agent (off by default) | `api/trader-agent-api.json` |
| gRPC Instruments | `src/Instruments/Instruments.Contracts/Protos/pricing/instruments/v1/` |
| gRPC Pricing parameters | `src/PricingParameters/PricingParameters.Contracts/Protos/pricing/pricing_parameters/v1/` |
| Answers of the APIs as the desk reads them | `web/packages/desk-kit/src/wire/<document>.generated.ts`, generated from the OpenAPI documents by `mise run desk:api-types` |
| Desk SignalR wire (hubs, methods, messages) | `web/packages/desk-kit/src/wire/deskWire.generated.ts`, generated from the gateway by `tests/Gateway.Tests/DeskWire` |

### REST endpoints

| Method | Path | Scope |
|---|---|---|
| `GET` | `/v1/underlyings` | `instruments.read` |
| `GET` | `/v1/underlyings/{underlyingSymbol}/expiries` | `instruments.read` |
| `GET` | `/v1/option-chains/{underlyingSymbol}/{expiryDate}` | `instruments.read` |
| `GET` | `/v1/option-contracts`, `/v1/option-contracts/{optionId}` | `instruments.read` |
| `POST` | `/v1/option-chains` | `instruments.write` |
| `POST` | `/v1/option-chains/reconciliations` | `instruments.import` |
| `GET` | `/v1/underlying-pricing-parameters`, `/{underlyingSymbol}`, `/{underlyingSymbol}/revisions` | `pricing-parameters.read` |
| `PUT` | `/v1/underlying-pricing-parameters/{underlyingSymbol}` | `pricing-parameters.write` |
| `POST` | `/v1/underlying-pricing-parameters/calibrations` | `pricing-parameters.write` |
| `GET` | `/v1/positions` | `positions.read` |
| `GET` | `/v1/requests` | `request-history.read` |
| gRPC | `pricing.request_history.v1.RequestHistoryService/StreamSettledRequests` (the settled requests of one underlying over at most 31 days) | `request-history.read` |
| `GET` | `/v1/economic-events`, `/v1/venue-announcements` | `market-news.read` |
| `GET` | `/v1/accounts/{accountId}`, `/v1/accounts/{accountId}/movements`, `/v1/accounts/{accountId}/options`, `/v1/settlements`, `/v1/settlement-opening`, `/v1/margin-calls`, `/v1/reserve`, `/v1/reserve/network` (404 without a test network) | `token-ledger.read` |
| `PUT` | `/v1/deposits/{movementId}`, `/v1/issuances/{movementId}`, `/v1/transfers/{movementId}`, `/v1/redemptions/{movementId}` | `token-ledger.move` |
| `GET` | `/v1/accounts/mine` (a client's own token account, without who recorded its movements) | `token-ledger.read-own` |
| `GET` | `/v1/requests/mine` (a client's own requests, without the desk's decisions) | `request-history.read-own` |

Through the gateway they are reached under `/api/instruments/…`, `/api/pricing-parameters/…`, `/api/positions/…`, `/api/request-history/…`, `/api/market-news/…` and `/api/token-ledger/…` with the session cookie and the `X-CSRF: 1` header; every route that changes something, and positions, request history, market news and the token ledger, require the `trader` desk role, except `/api/request-history/mine` and `/api/token-ledger/accounts/mine`, which a `client` reads.

### Hubs

| Hub | Methods |
|---|---|
| `/hubs/option-chains` | `StreamTheoreticalValues(underlying, expiry)`, `DescribeVenues(underlying)`, `DescribePricingInputs(underlying, expiry)`. Trader: `DescribeDeskVolatilityMarks(underlying, expiry)`, `ChangeDeskVolatilityMarks(underlying, expiry, atTheMoneyShift, skewShift, expectedVersion)` |
| `/hubs/quote-requests` | Client: `RequestStream`, `RequestStrategy`, `WatchStream`, `Accept`, `Cancel`. Trader: `WatchBlotter`, `AdjustAutomaticPricing`, `PriceManually`, `ShiftVolatility`, `Pull`, `Resume`, `Reject`, `HaltQuoting`, `ResumeQuoting`, `DescribeDesk` |

The exact signatures are those of `web/packages/desk-kit/src/wire/deskWire.generated.ts`, regenerated from the gateway.

## Desktop cockpit

Each release carries the installers of the desktop cockpit (decision 0056): `dmg` for macOS (Apple silicon and Intel), `-setup.exe` for Windows, `deb` and `rpm` for Linux, with `desktop-checksums.sha256`. Check where a file comes from before opening it:

```bash
gh attestation verify <installer> --repo riadmaouchi/PricingDemo
```

The installers carry no paid certificate. On macOS, the first opening is refused: allow the application in System Settings, Privacy and Security. On Windows, SmartScreen asks for a confirmation.

At its first opening the application explains where to write `settings.json`, with the address of the desk and of its sign-in page.

The application updates itself on macOS and Windows when it is closed, once the maintainer has created the update key. It is created once, free, and is not an Apple or Microsoft certificate:

```bash
cd desktop && npm ci && npm run tauri -- signer generate -w ~/.tauri/pricing-desk.key   # asks for a password
gh secret set DESKTOP_UPDATE_PRIVATE_KEY < ~/.tauri/pricing-desk.key
gh secret set DESKTOP_UPDATE_PRIVATE_KEY_PASSWORD
gh variable set DESKTOP_UPDATE_PUBLIC_KEY < ~/.tauri/pricing-desk.key.pub
```

Keep the private key and its password somewhere safe: without them the installed applications can no longer be updated. An application installed before the key exists has to be installed again once.

From any application, Cmd+Shift+D (Ctrl+Shift+D on Windows and on Linux under X11) brings the desk and its windows to the front. Another shortcut goes in `settings.json` as `"showDeskShortcut": "Alt+F9"`, and an empty text turns it off. It must hold Command, Control or Alt, otherwise the application says so instead of opening the desk; a shortcut already taken by another application does nothing, and the desk opens without it.

On macOS and Windows an icon stays in the menu bar or the notification area while the desk is open: show the desk, open it at login (off until you tick it), quit.

The windows opened from the desk come back at the next start, on the screens they were on. Closing the main window closes the others and remembers them.

To build the installer of your own system: `cd desktop && npm ci && npm run tauri -- build`.
