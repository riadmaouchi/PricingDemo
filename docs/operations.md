# Operations

## Observability

Every service exports logs, traces and metrics over OTLP. Under Aspire they reach the Aspire dashboard. In Kubernetes the OpenTelemetry collector sends them to Prometheus (native OTLP ingestion), Tempo and Loki, and Grafana links the three: from a trace to its logs, from logs to their trace. On the workstation monitoring is off by default and turned on with `mise run platform:monitoring on`, which no longer fits next to the full platform (see the pitfall of 15 December 2026): monitoring chart upgrades are proven by CI and validated on staging; logs and traces stay off there (`logsAndTraces: false`). On Azure, traces and logs go to Application Insights instead of Tempo and Loki, and Prometheus copies its metrics to Azure Monitor ([configuration](configuration.md#azure-monitoring)).

```mermaid
flowchart LR
    svc[.NET services<br/>OpenTelemetry SDK] -- OTLP --> col[OpenTelemetry collector]
    pods[Container stdout<br/>nginx, NATS, PostgreSQL, Keycloak, Envoy] -- filelog DaemonSet --> col
    col -- metrics --> prom[(Prometheus)]
    col -- traces --> tempo[(Tempo)]
    col -- logs --> loki[(Loki)]
    kubelet[kubelet, cAdvisor, kube-state-metrics] --> prom
    exporters[CloudNativePG and NATS PodMonitors] --> prom
    prom & tempo & loki --> graf[Grafana]
```

### Meters

| Meter | Instruments |
|---|---|
| `Pricing.Engine` | Chain revaluations and their duration, spot age at revaluation, composite spot contributors |
| `Quoting.Streams` | `quoting.refresh_delay`: time from the valuation of a chain to the executable quote a request produces from it, by underlying (decision 0034 watches it against the revaluation time) |
| `MarketData.Feeder` | Quotes and failures per venue, publications, deferred publications |
| `Gateway.Streaming` | Open trader streams, snapshot and delta messages, option values sent |
| `Gateway.Desk` | `desk.web_vitals` histogram (LCP, INP, CLS, FCP, TTFB by rating), `desk.screen_delay` (seconds until a price is on screen, since the venue quoted its spot or since the engine valued it), `desk.browser_failures` by kind (`screen` for a screen that stopped, `script`, `file`), with the alert `DeskScreenStoppedInABrowser`; the log of the gateway names the error and its place |
| `Messaging` | Publications and consumption, `messaging.redeliveries`, `messaging.dead_letters`, `messaging.outbox_postponements` |
| `TraderAgent` | `desk.agent.tokens` by trader, model and kind (`input`, `cached-input`, `output`, `unreported-output` for an answer whose end never came), `desk.agent.actions` by action, outcome (`Waiting` when shown, then how it ended) and whether it ran alone, `desk.agent.refusals` by tool and reason for what the agent asked and was refused before any proposal, `desk.agent.events` by kind for what it was told without being asked, `desk.agent.switched-off` for the times a trader stopped every action of the agent. A proposal nobody answered has no ending: the gap between `Waiting` and the other outcomes that did not run alone |
| `Microsoft.Orleans` | Grain activations, messages |

### Dashboards (folder *Pricing platform*)

Each one is explained with a picture in [the guide of the dashboards](dashboards.md).

| Dashboard | Indicators |
|---|---|
| Overview | Requests, 5xx ratio, p99 latency per service, internal gRPC, heap, Gen2 collections, CPU and memory per pod against its limit, throttling, restarts |
| Pricing engine | Revaluations per second, p99 duration, spot age, watched chains, Orleans activations and messages |
| Market data | Quotes and failures per venue, composite contributors, publications |
| Trader streaming | Open streams, snapshot and delta messages, values sent, share of deltas, delay until the price is on screen |
| Service objectives | Error budget left of each objective, now and over time, speed at which it is spent, share of late events, alerts firing |
| Trader assistant | Tokens per trader and kind, share of the input read from the cache, proposals accepted, actions by outcome, run without approval, or refused |

A new dashboard is one JSON file in `deploy/helm/pricing-platform/files/dashboards`, delivered in the `pricing-platform-dashboards` ConfigMap, with its picture and its panels in the guide.

### Alerts (`PrometheusRule`)

What each alert means, what to look at and what to do: [the cards of the alerts](alerts.md). A new alert comes with its card.

Stale spot, composite spot resting on one venue, silent venue, error rate above 2 %, pod above 90 % of its memory limit, pod restarts, a message of the outbox the broker has refused for ten minutes. For the assistant: a trader above 80 % of a day of tokens over 24 hours, an action refused more than five times in 15 minutes, an action run without approval, a trader who stopped its actions.

**Prices against the market.** Every five seconds the engine measures how far the smile fitted on each expiry sits outside the bid-ask of the venues, in volatility points, and the same for the shadow surface (`pricing.model.outside_spread`). The average of the hour and of the day are recorded per underlying (`files/alerts/model-against-the-market.yaml`, unit-tested with `promtool`, two panels of the *Pricing engine* dashboard). `SmilesDriftFromTheMarket` warns when the hour is above half a point and twice the day before, or above one point whatever the day before; the smiles were measured at 0.22 points on 2 December 2026 (decision 0016). The smile is read before its correction strike by strike, so prices sit closer to the market than this figure; it is the drift that matters.

**Books of the desk.** The positions keep, next to the trades they book (`quoting.trades-executed`), what each request declared when it settled (`quoting.requests-settled`): two messages of their own, so losing one shows. Every hour each replica compares the last seven days, except the last hour whose messages may be on their way (`ReconcileTheBooks`), and measures the gaps by kind (`positions.reconciliation.gaps`):

| Kind | Meaning |
|---|---|
| `TradeNotBooked` | A request settled as traded has no trade in the book; look for it in `messaging.dead-letters` |
| `TradeBookedDifferently` | The quantity or the side booked for a leg is not the one settled |
| `TradeNeverSettled` | A trade was booked whose request never settled |
| `PositionApartFromItsTrades` | A position is not the sum of its trades |
| `ExpiredPositionNotSettled` | A position is still open two days after its expiry, most often for want of a delivery price |

Any gap raises `BooksOfTheDeskDisagree` (critical) and the service logs its option, request and quantities; `BooksOfTheDeskNotReconciled` warns when no reconciliation went to its end for hours. The reconciliation only reads: a gap is corrected by a person. 
**Exposure of the desk.** The limits of the desk are checked against an exposure the desk grain keeps on its own. Every ten minutes each quoting silo compares the units of each option it counts with the open positions (`StreamOpenPositions`, scope `positions.read`), hedges on the underlying and expired options aside. A trade is reserved in the exposure before it is booked, so a gap counts only when the same units miss for two comparisons in a row (`quoting.exposure.gaps`). `DeskExposureDisagreesWithThePositions` (warning) then tells that limits are checked against a wrong quantity; the silo logs the option and both quantities. A chain held since before the desk kept its units is left out until it expires.

**Books of the token.** The token ledger settles the same trades on its side. Every hour it reads the client trades of the positions over gRPC (`StreamBookedTrades`, scope `positions.read`) for the same period, never before the first trade it received, and compares their quantity, side and premium with its own (`ReconcileWithTheBook`, `token_ledger.reconciliation.gaps`): `TradeNotInTheLedger`, `TradeKeptDifferently`, `TradeNotInTheBook`. A gap raises `TokenLedgerDisagreesWithThePositions` (critical) and the service logs what each side keeps; `TokenLedgerNotReconciled` warns when no comparison went to its end for hours. A trade waiting for its payment is not a gap: the ledger knows it. A ledger that never received any trade has nothing to compare, and says nothing.

### Service objectives of the money path

Three objectives over 30 days, described in `deploy/observability/service-objectives.yaml`. [Sloth](https://sloth.dev) writes their rules from that description (`mise run objectives:generate`) into `files/alerts/service-objectives.yaml`, the `<release>-service-objectives` rule ([decision 0104](decisions/0104-sloth-writes-the-rules-of-the-objectives.md)):

| Flow | Good event | Objective |
|---|---|---|
| Tick to desk | A revaluation runs on a spot at most 1 s old (`pricing.spot.age`) | 99 % |
| Request to quote | A request for stream follows a revaluation of its chain within 25 ms (`quoting.refresh_delay`) | 99 % |
| Hit to booking | An executed trade reaches the desk positions within 5 s (`positions.booking.delay`) | 99.9 % |

Each has one alert, `<Flow>ErrorBudgetBurning`, with two severities. The number of times the share of bad events exceeds what the objective allows is read over a long window, and over a short one so that the alert ends with the trouble:

| Severity | Speed | Read over | A steady pace would spend the 30-day budget in |
|---|---|---|---|
| critical | 14.4 times | 1 h and 5 min | 2 days |
| critical | 6 times | 6 h and 30 min | 5 days |
| warning | 3 times | 1 day and 2 h | 10 days |
| warning | 1 time | 3 days and 6 h | 30 days |

The `deployment` group writes the rules again and refuses a file that differs from its description, then tests them with `promtool` (`deploy/observability/tests`, `serviceObjectiveRules`). What is left of a budget is recorded too (`slo:period_error_budget_remaining:ratio`) and shown by the *Service objectives* dashboard, over what Prometheus keeps: 15 days on the shared environments, 6 hours on the workstation, where the slow windows see no further than that. Latencies of the platform meters in seconds share buckets from 1 ms to 30 s (`PlatformMeters`), so the objectives read exact buckets. Alerts still have no receiver: that waits for an on-call channel on a running staging.

### Continuous profiling (on demand)

`mise run platform:profiling on` installs Pyroscope in `monitoring` and attaches its .NET profiler to every JIT service (gateway, silo, the three APIs): an init container copies the profiler (`deploy/profiling`, debug symbols stripped) into an `emptyDir`, and the CLR loads it through `CORECLR_*` variables. CPU, allocations, lock contention, exceptions and GC are sent every 10 s, labelled by service. The Native AOT feeder has no CLR to attach to and the desk is nginx: neither is profiled. `off` removes Pyroscope and restarts the services without the profiler. Read the profiles in the Pyroscope UI (`kubectl -n monitoring port-forward svc/pyroscope 4040`) or in Grafana (datasource *Pyroscope*) when monitoring is on. See [decision 0018](decisions/0018-continuous-profiling-on-demand.md).

## Desk controls

What a trader can set over the market, where it is recorded and how the chain goes back to the market.

| Control | Set by | Recorded | Back to the market |
|---|---|---|---|
| Forced volatility or carry ([decision 0019](decisions/0019-desk-forces-pricing-parameters.md)) | **Parameters** of a chain, `PUT /v1/underlying-pricing-parameters/{symbol}` with `forcesVolatility` or `forcesCarry` | A revision with its author in PostgreSQL (`pricing_parameters`), listed by `/revisions`; calibration never overwrites a forced value | Save the parameters with the force unticked: the smile and the put-call parity (or the futures carry) take over at the next revaluation |
| Desk marks ([decision 0022](decisions/0022-desk-fair-price-from-volatility-marks.md)) | **Parameters** of a chain, `ChangeDeskVolatilityMarks` | Revisions per expiry with author in the `desk-state` store, applied to the chain grain | Set both shifts to 0: the desk fair equals the theoretical value again |
| Request volatility shift ([decision 0020](decisions/0020-quotes-carry-their-pricing-and-a-volatility-shift.md)) | The blotter, `ShiftVolatility` | A decision of the request, the desk parameters untouched | Shift back to 0, or let the request settle |
| Manual price, pull, rejection | The blotter | Decisions of the request with their author, archived by RequestHistory once settled | Back to automatic pricing, **Resume** |
| Desk halt | The blotter, `HaltQuoting` with a reason | The desk grain in `desk-state` | `ResumeQuoting` accepts new requests again; the prices the halt pulled stay pulled until resumed one by one |
| Raise of a limit | The risk strip: one trader asks with a reason, another approves | The desk grain in `desk-state` | It ends by itself at midnight UTC; any trader ends it earlier with **End** |

Every decision of the settled requests is exported for an audit as CSV: `GET /v1/requests/decisions?settledFrom=…&settledBefore=…` on RequestHistory (`/api/request-history/requests/decisions` through the gateway, desk scope `request-history.read`), at most 31 days per call, oldest first, read from the database as a stream. One line per decision (time, author, kind, detail) and a last `Settled` line per request with its outcome, trade or rejection reason; a cell starting like a formula (`=`, `+`, `-`, `@`, tab) is prefixed with a quote so a spreadsheet never runs it (`DecisionAudit`).

On Azure, the same lines are archived every night at 01:00 UTC, one file per finished day, where nobody can change them for five years ([decision 0078](decisions/0078-the-decision-log-is-archived-where-nobody-can-change-it.md)). The name of a file ends with the SHA-256 of its content: `shasum -a 256 <file>` proves it is intact. The job logs `Completed` as a warning when a day gets a second file: find out whether a request was archived late or somebody changed the database.

The pricing inputs a chain was really valued with (volatility and carry sources, rate, dividend, discount factor, forward) are shown in the same panel (`DescribePricingInputs`), and each trade keeps them leg by leg in its pricing trace. Futures carry ([decision 0021](decisions/0021-forward-curve-from-venue-futures.md)) replaces the calibrated rate on an expiry the put-call parity cannot read.

A message no consumer could handle after 20 attempts (about 15 minutes of backoff) goes to `messaging.dead-letters` with its origin topic, consumer group, reason and attempts in headers; `messaging.dead_letters` counts them. Read it with the broker tools (`nats`, `rpk topic consume messaging.dead-letters`), fix the cause, then republish the message to its origin topic: handlers are idempotent, so a resend that already took effect is ignored.

## Troubleshooting

| Symptom | Where to look |
|---|---|
| Internal calls fail in development (TLS, `UntrustedRoot`) | `dotnet dev-certs https --trust` was not run |
| A service stops at once under Aspire | Aspire dashboard, *Console* tab; in `Development`, dependency injection lifetimes are validated (a scoped service in a singleton fails the start) |
| No theoretical value, `401` in the silo logs | `ServiceAuthentication__ClientId` or `ServiceAuthentication__ClientSecret` of the `pricing-engine` client; Keycloak `CLIENT_LOGIN_ERROR` events give the reason |
| Chain stuck on "Connecting to the pricing engine…" | No listed chain or no parameters: **Synchronize** then **Calibrate** in Markets, or `PUT /v1/underlying-pricing-parameters/{symbol}` |
| Calibration slow then failing | A market source is unreachable: calibration answers "missing market data", never a 500 |
| Desk shows a stale spot | Markets view and the *Market data* dashboard: is a venue silent, is its flag on? |
| Desk returns to sign-in | Keycloak no longer renews the session (restarted, `invalid_grant`): the gateway closes the session with a 401 on purpose |
| Silo restarting in a loop | Orleans membership (Valkey) reachable? Ports 11111 and 30000 allowed by the network policies? |
| Gateway answers 504 on a new API | The API must be in the `keycloak` ingress edge of `templates/network-policies.yaml` |
| Migration blocked | `kubectl -n pricing logs job/<service>-migrate-database-<digest>` |
| Reconciliation failing | `kubectl -n pricing get cronjobs`, then the logs of the last `instruments-api-reconcile-option-chains-*` job |
| A database is slow | `kubectl -n pricing exec <release>-<database>-db-1 -c postgres -- psql <database> -c "select calls, round(mean_exec_time) as ms, query from pg_stat_statements order by total_exec_time desc limit 10"`: the requests that cost the most since the last restart |
| A migration fails on `lock timeout` | A request holds the table it changes: the job tries again three times; past that, find the request in `pg_stat_activity` |
| New database times out | Read the PgBouncer pooler logs for login attempts first |
| A chain is valued away from the market | **Parameters** of the chain: a forced volatility or carry, desk marks, or a `Parameters` volatility source (too few quoted strikes for a smile, see [desk controls](#desk-controls)) |
| A client is refused a request (`TooManyOpenStreams`, a risk limit) or the whole desk refuses | `DescribeDesk` (blotter header): open requests per client, limits of `Quoting` ([configuration](configuration.md)), a desk halt and its reason |
| `messaging.dead_letters` grows | The `messaging.dead-letters` topic holds each message with its reason; see [desk controls](#desk-controls) |
| Workstation delivery does not converge | `eng/followPlatformDeliveryCommand.ts` prints the applications not delivered and the stuck pods with their reason; read logs and events instead of waiting for a status |
| OIDC "Correlation failed", every quote expired on the desk | The machine clock drifted after the Mac slept: `mise run platform:clock` |
| `ImagePullBackOff` after a machine restart | The local registry is down: `mise run platform:start` starts it |
| API server, etcd or controller-manager restarting | Memory pressure on the Mac (see below); `kubectl get --raw /readyz`, `podman exec <node> uptime` |

```bash
kubectl -n pricing get pods
kubectl -n pricing logs deploy/pricing-silo -f
kubectl -n pricing get clusters.postgresql.cnpg.io
kubectl -n argocd get applications
helm -n pricing test pricing-platform --logs
```

## Workstation sizing

The Podman machine has 12 GB ([decision 0008](decisions/0008-podman-machine-at-12-gb.md)). On a 16 GB Mac:

- run Aspire or the Kubernetes platform, not both;
- do not run Stryker, benchmarks, the Coyote suite, .NET builds or Dagger while images build or a delivery runs: macOS kills the machine (krunkit) without a trace when memory runs out;
- close memory-hungry applications before a delivery: with an IDE (about 7 GB) and a browser (3 GB) open, macOS swapped the machine memory, etcd timed out and the control plane restarted in a loop;
- run long checks under `caffeinate -s -i`, and `mise run platform:clock` after the Mac slept;
- `mise run workstation:clean` keeps the disk under control (the machine disk only grows by itself).

On Windows the workstation is the WSL 2 distribution ([decision 0026](decisions/0026-windows-runs-the-linux-workstation-in-wsl.md)):

- memory comes from `%UserProfile%\.wslconfig` (`memory=12GB`, written by `eng/workstation-tooling.sh install`); change it there, then `wsl --shutdown`, since `platform:resize` cannot resize WSL from inside;
- `autoMemoryReclaim=gradual` hands the page cache back to Windows after an image build;
- the sparse distribution disk only grows: `mise run workstation:clean` trims it, and the free space guard reads the Windows drive that holds it;
- the desk opens in the Windows browser on `https://pricing.localtest.me:8443` through mirrored networking, with the gateway certificate trusted in the Windows user store by `platform:open`.

Measured footprint of the workstation render: 0.46 CPU and 2.1 GiB requested, 5.5 GiB of limits for every component deployed by Helmfile; the desk load test with 50 traders produced 1,013 messages per second for a gateway at 180 MB ([benchmarks](benchmarks.md)).

## Known limits

What is left to do is on the [roadmap](roadmap.md).

| Topic | State |
|---|---|
| Dapr redelivery after `RETRY` with `pubsub.redis` | Test skipped explicitly, to investigate |
| Very large chains | Columnar updates stay off the Large Object Heap up to about 5,300 options; viewport streaming to decide on a benchmark |
| Native AOT | The feeder (decision 0015); not possible with Orleans and EF Core |

### Delivering a release

Staging and production run released versions only: `imageTag` in `deploy/environments/staging.yaml` and `production.yaml` names a version published to `ghcr.io/riadmaouchi/pricing` by the `release` job, signed by the workflow identity that the Kyverno policy requires (`supplyChain.signingIdentityRegularExpression`).

| Environment | How its version moves |
|---|---|
| Staging | Once a release is published and signed, its `release` job opens `chore(deploy): promote X.Y.Z to staging`, which moves `imageTag` in `staging.yaml` (`ci/cli/promoteStagingCommand.ts`) and starts its own checks: merging it delivers the release through Argo CD, reverting it rolls staging back. The release pull request no longer moves staging, so staging never names images that are not published yet |
| Production | A pull request `chore(deploy): promote X.Y.Z to production` moves `imageTag` in `production.yaml` once the version has run on staging. Kargo opens it after 24 hours on staging when `components.kargo` is on ([decision 0101](decisions/0101-kargo-proposes-production-what-staging-has-proven.md)); until then it is written by hand |
| Rollback | The same pull request with the previous version; database migrations are expand/contract, so the previous version runs on the newer schema |
| Workstation | Content tags of the images built locally, never a release (`.local/image-tags.yaml`) |

Within an environment, staging and production deliver the gateways and the APIs as Argo Rollouts canaries (`components.argoRollouts`): 25 % of the pods for a minute, then 50 % for a minute, then all of them. From the first step, an analysis reads Prometheus every 30 s (`progressiveDelivery.analysis`, `<release>-canary-health`): more than 1 % of server errors or a p95 latency above 500 ms on the service, twice in a row, aborts the canary and the stable pods take every request again. The analysis reads the whole service, so a canary only fails when its errors show in the total. The Orleans silo and the market data feeders keep rolling updates (`canary: false`): silos of two versions already serve together during a rolling update, and the feeders have no request to measure.
