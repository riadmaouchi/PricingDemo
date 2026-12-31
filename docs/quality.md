# Quality and CI

## Testing pyramid

| Level | Projects | Tools |
|---|---|---|
| Unit and properties | `*.Entities.Tests`, `*.UseCases.Tests`, `MarketData.Tests`, `MarketData.Feeder.Tests`, `Gateway.Tests`, `Instruments.Adapters.Tests`, `Pricing.Adapters.Tests` | xUnit v3 on Microsoft Testing Platform, FsCheck (put-call parity, arbitrage bounds, greeks against finite differences, implied volatility round trips, values and greeks against QuantLib through QLNet within 1e-9, `BlackScholesModelProperties`), `FakeTimeProvider`, Shouldly |
| Orleans | `Pricing.Grains.Tests` | `TestCluster` with two silos, silo failure, two interleaved feeders, request for stream scenarios |
| Composition | `Pricing.Silo.Tests` and one composition test per host | The container built with Development validation (no scoped service in a singleton) |
| Transport contract | `Messaging.ContractTests` | The same contract against real NATS, Redpanda and Dapr (Testcontainers), including chaos and resends |
| API and database | `Instruments.Api.IntegrationTests`, `PricingParameters.Api.IntegrationTests`, `Positions.Api.IntegrationTests`, `TokenLedger.Api.IntegrationTests` | `WebApplicationFactory`, PostgreSQL and NATS in Testcontainers, signed JWTs, outbox end to end, idempotent migrations, schema per service, two API pods on one database, Respawn |
| Gateway | `Gateway.IntegrationTests` | Two gateways sharing the session key ring in Valkey |
| Architecture | `Architecture.Tests` | ArchUnitNET: layer dependencies, context isolation, naming, Coyote coverage of shared state, no `System.Threading.Lock` |
| Concurrency | `Concurrency.Tests` with `Concurrency.Scenarios` | Microsoft Coyote systematic exploration, strict |
| Desk | `web` | Vitest, Testing Library, axe-core, Stryker JS, Playwright in Chromium and WebKit |
| Charts | `deploy/helm/pricing-platform/tests`, `deploy/helm/azure-foundations/tests`, `deploy/helm/azure-cluster/tests` | helm-unittest, kubeconform, Trivy configuration scan, `helm test` |
| Recovery | `eng/podRecoveryCommand.ts` | Every week, on the platform installed in CI with the simulated market: one pod at a time is lost without warning (pricing silo, gateway, feeder, broker, desk state, instruments database) while a trader watches a chain; the longest time without a price is reported and fails the `recovery` group beyond what each loss tolerates |
| Mesh | `ci/src/serviceMesh.ts` | Every week, and for a change of the network policies or of the mesh: the platform installed with strict mutual TLS; a pod of the mesh reaches the gateway, the same pod outside it is cut off, Prometheus reads every target, a trader calibrates and trades |
| Assistant | `TraderAgent.Evaluation.Tests` | Recorded instants of the desk, graded in code; a scripted model in CI, the billed one only on an explicit run ([how](azure-setup.md#ask-the-evaluation-questions-first)) |
| Backtest results | `Quoting.Backtests.Scenarios.Tests` | Ten minutes of a generated bitcoin market (a shock, wider spreads, a silence), priced by QuantLib so that a mistake in our model cannot move the market with it, go through the code of the backtests: chain replay, 60 requests under four pricing rules, a TWAP, a VWAP and a POV hedge. Every figure is compared with `recorded-results.json`. A difference says that a result changed, not that it is worse: when it is meant, record it again (`UPDATE_BACKTEST_RESULTS=1 dotnet test tests/Quoting.Backtests.Scenarios.Tests`) and explain it in the same pull request |
| Performance | `benchmarks/Pricing.Benchmarks` | BenchmarkDotNet with `MemoryDiagnoser`, allocation budget |

Rules for tests: never `Thread.Sleep` nor a fixed delay to wait for a condition (wait for the condition with a timeout), always pass `TestContext.Current.CancellationToken`, read the test count of a run and not only its exit status.

### Recovery after losing a pod

The weekly `recovery` group installs the platform on the simulated market with one replica of each service, kills one pod at a time without warning and reads how long the trader watching a chain received nothing. The chain must end on a fresh spot. First complete run, 27 December 2026:

| Lost | Pods before | Longest time without a price | Tolerated |
|---|---:|---:|---:|
| Pricing silo | 1 | 18.3 s | 60 s |
| Gateway | 1 | 1.5 s | 15 s |
| Market data feeder | 2 | 0.3 s | 10 s |
| Messaging broker | 1 | 1 s | 20 s |
| Store of the desk state | 1 | 0.3 s | 10 s |
| Instruments database | 1 | 0.3 s | 10 s |

The silo took 5.6 to 18.3 s over four runs. The figure is the silence of the stream: while the broker is away the desk still receives values computed on the last market it knows. Two silos, as in the shared environments, are not measured here.

### Restore of the databases

The same weekly group then proves the backups (`eng/databaseRestoreCommand.ts`). The platform archives its databases to an S3 server inside the cluster; the services stop, every database is restored from its archive in a second namespace, and each table is compared with the original by its number of rows and a digest of their content, read with the role of the service. The restored databases must then be backed up in turn. Nothing is deleted: the originals stay beside. On 27 December 2026 seven databases, Keycloak included, and about a million rows came back identical in 80 s.

`positions` and `request-history` are empty on that platform, where nobody trades: only their tables are proven. An S3 server of the cluster stands for the object storage of the shared environments, whose credentials and permissions are not proven here.

## Quality gates

| Gate | Rule | Enforced by |
|---|---|---|
| Build | Warnings are errors, `latest-recommended` analyzers, code style enforced in build (IDE0005 unused usings, IDE1006 naming) | `Directory.Build.props`, `.editorconfig` |
| Banned APIs | No `DateTime.UtcNow`, `DateTimeOffset.UtcNow`, `Stopwatch`, `Task.Delay` without `TimeProvider`, `Thread.Sleep`, `CancelAfter`, `System.Threading.Timer`, `System.Threading.Lock` in `src/` | `src/BannedSymbols.txt`, RS0030 |
| Format | Whitespace, style, import order, analyzers as committed; a pull request checks its changed C# files, or the whole solution when `.editorconfig` or the shared build files change; the night checks the whole solution | `dotnet format --verify-no-changes` (Dagger `code-format`) |
| Inspection | No rule of the ReSharper engine with more warnings than the recorded baseline (21 on 2026-11-29); lower it when you fix findings | `mise run code:inspect`, Dagger `code-inspection` |
| Mutation | Mutation score of the changed projects never decreases; the pipeline breaks below 80, or below the floor a newly measured target carries in `ci/mutation-targets.json` (`breakAt`) until its tests reach 80 | Stryker.NET (`--test-runner mtp`), Stryker JS |
| Concurrency | Every type sharing state between threads is explored by a Coyote scenario, without uncontrolled call | `Concurrency.Tests`, `ConcurrencyRulesTests` |
| Allocations | Every benchmark within its budget (+10 % + 64 B) | `benchmarks/allocation-budget.json`, Dagger `benchmark-allocation-budget` |
| New migrations | On pull requests, the SQL of each new migration is read by Squawk: no index built or constraint checked while the table refuses writes (`IsCreatedConcurrently()`, `NOT VALID` then `VALIDATE`), no statement PostgreSQL cannot read. Four rules are left out in `ci/squawk.toml`: bounded texts and 32-bit versions are deliberate, the lock timeout is set for every migration by its job (5 s, `databaseMigrations.lockTimeout`), and a long migration is stopped by the deadline of the job | Squawk, `migrationsHoldNoLongLock` |
| One major version of PostgreSQL | The client that prepares the managed databases and the server the pipeline checks it on have the major version that Azure runs (`ci/test/dependencyUpdates.test.ts`); Renovate proposes no major of PostgreSQL, the three are moved together by hand |
| Tools a check installs | Renovate follows the versions of Squawk and Schemathesis, written in the code of the pipeline; the same test refuses a tool installed by name and version that nothing follows. Neither is merged by itself: Squawk reads nothing in a request without a migration, and the date that bounds the dependencies of Schemathesis is moved by hand |
| Contracts | No breaking change of OpenAPI, protobuf or a message between services against the base branch on pull requests | oasdiff, buf, `ci/src/messageContracts.ts` |
| Answers of the APIs | Through the gateway of the simulated platform, as a trader: generated requests, valid or not, never get a server error, a status, a content type or a body their OpenAPI document does not describe; every night with new requests, and on a pull request that changes an API with the same ones each time | Schemathesis, `eng/apiConformanceCommand.ts` |
| Migrations | The EF Core model matches the migrations | `dotnet ef migrations has-pending-model-changes` |
| Desk | Lint, types, knip, tests, axe, contrast, bundle budget, end to end | see [desk.md](desk.md#quality-gates-of-the-desk) |
| Request lifecycle | 500 random sequences of desk and client actions keep a request for stream consistent (`QuoteStreamLifecycleProperties`) | FsCheck |
| Desk calculations | Random amounts, packages, prices set by hand and scenarios keep their rules: an amount is read as its language writes it, a payoff stays within the gain and the loss it announces, a price set by hand never crosses the fair, a proposed hedge improves the worst shock (`*.properties.test.ts`); a failure prints the smallest case and the seed that replays it | fast-check |
| Visual | Every view in three themes and two browsers matches its recorded screenshot, volatile regions masked | Playwright `toHaveScreenshot` |
| Kit references | Every story, in each of the three themes, shows its texts and matches its reference taken on Linux in CI from the static Storybook (`web/stories-visual`); a story without a reference fails the desk group and its reference is written into the `story-references` of the desk reports, to be committed; a difference comes out as expected, actual and diff in `story-differences` | Storybook, Playwright `toHaveScreenshot` in Dagger (`deskStoryReferences`) |
| Rendering | Median of three 10 s windows of the streaming chain under `e2e/render-budget.json`, measured without the Playwright recorder, every night and when the scenario changes (`renderingBudget.spec.ts`) | Playwright and Chrome DevTools |
| Desk load | Distinct traders signing in, streaming chains and requesting prices stay within `web/load/load-budget.json` | k6 (`mise run desk:load`, Dagger `desk-load`) |
| Desk load beside backtests | Clients are quoted within the same budget while a trader runs one backtest after another | k6 (`mise run desk:load-backtests`) |
| Desk load beside the assistant | Clients are quoted within the same budget while ten traders use the assistant, which watches the desk for them | k6 (`mise run desk:load-assistant`) |
| Scenarios played | Every end-to-end scenario carries a tag that says when it runs: `@smoke` on every pull request, `@nightly` and `@outage` at night, `@calibration` before them, `@workstation` by hand (visual references); the desk group refuses one without a tag, which no run would ever play | `playwright test --list` (`ci/src/unplayedScenarios.ts`) |
| Trusted Types | The desk requires Trusted Types (`require-trusted-types-for 'script'`); only the default policy exists and it refuses any string with markup; no violation across every view | nginx CSP, `check-security-headers.mjs`, `e2e/trustedTypes.spec.ts` |
| Footprint | CPU and memory at rest of each platform container under `deploy/footprint-budget.json` (+15 % + 16 MiB, CPU ×1.5 + 0.05 core) | `node eng/platformFootprintCommand.ts` | see [desk.md](desk.md#quality-gates-of-the-desk) |
| Security | No vulnerable dependency, no secret, no SAST finding, no HIGH or CRITICAL image CVE, rendered manifests scanned | NuGet audit, `npm audit`, OSV-Scanner, gitleaks, Semgrep, zizmor, Trivy |
| Deployment | Schemas, namespaces, Pod Security, network policy selectors, Argo CD ordering, reproducible renders | `mise run platform:verify`, Dagger `deployment-checks` |

## A main that cannot break silently

Two pull requests, each green, once broke `main` together (a test and a signature met at merge). A `build` job now compiles the solution in Release and type-checks the desk (`buildGate` in Dagger) on every pull request and every push to `main` whose changes can break compilation (`buildsCode`): a broken `main` shows in minutes as one named job. Until 19 December 2026 the groups waited for it, which put its 3 min 30 in front of every pull request; they now start with it, each compiling on its own engine as before, and `checks` still requires it. A broken build then also fails the groups that compile, a few runner minutes spent for the 3 min 30 saved on every other pull request.

Requiring branches up to date with `main` before merging was tried and turned off the same day: every merge sent every other green pull request back to a full run, and with about ten open pull requests the 20 concurrent jobs of the free runners queued for hours. A dispatched run (`workflow_dispatch` with `base-ref` and `pull-request`) is still planned like a pull request; the release pull request uses it.

## Runner minutes counted every day

The daily `watches` report adds the runner minutes of every CI job of the last seven days per group, whatever its outcome, each job rounded up to the minute as GitHub counts it, with each group's share (`runnerMinutesByGroup` in `ci/budget/stageBudget.ts`). Next to the median duration against `ci/stage-budget.json`, it shows where the free runners go: on 17 December, a mutation group mutating a whole project for a changed test took 1 h 40 of them.

## Failed tests on their lines

When a group fails on a pull request, `ci/cli/failureAnnotations.ts` reads the TRX reports it exported and writes one GitHub annotation per failed .NET test, on the first line of our code in its stack trace (`src/`, `tests/` or `benchmarks/`), with the assertion message; GitHub shows them in the run and on the lines of the "Files changed" tab. Compile errors already fail the `build` job first.

## One issue per watch

The daily `watches` workflow follows two things that no change causes, each with an issue of its own that closes itself once its watch passes: the advisories and image vulnerabilities, and the duration of each check group over the week against `ci/stage-budget.json` (the issue lists the groups above their budget). They shared one issue until 25 December 2026, which blamed an advisory while the checks were only slow (`watchReportRequests` in `ci/src/watchReport.ts`).

## Flaky tests named every day

The daily `watches` workflow lists the CI jobs of the week that failed and then passed on a rerun of the same run, reads the log of each failed attempt and names the tests that failed there (desk Vitest, .NET Microsoft Testing Platform and Node test runner formats, `failedTestsOf` in `ci/budget/pipelineHealth.ts`), ranked by the attempts they failed, in the job summary and the watches issue. A test named there is fixed at its cause (on 17 December, a view loaded on demand that came too late under coverage) or quarantined, never retried silently.

The summary of each group, on the page of its run, also tells what its shorter checks read even when everything passed: the new migrations read by Squawk (`contracts`), the requests Schemathesis sent to each API (`platform`), the end-to-end scenarios counted (`desk`) (`ci/src/summaryNotes.ts`, `ci/src/measuredFigures.ts`). The figures are also kept in the reports of the run (`figures.json`), where the quality page of the site reads them.

Within a run, a .NET test project that fails reruns only its failed tests once (`testedWithReport`, `rerunFilterOf` in `ci/src/testReports.ts`). Tests that pass on that rerun are flaky: the group still fails, they are listed under "Flaky tests" in its summary and logged as `flaky test: <run>: <test>`, and the watches add them to the week's count (`rerunFlakesOf`); a test that fails again is a regression. The group stays red until the flaky test is fixed at its cause. The desk does the same with Vitest: when its tests fail, the files holding the failed tests are run once more (`failedDeskTestsOf`, `deskFilesToRerun`, read from the JSON report), and tests that pass then are named as flaky in the group that ran them.

A pull request runs the desk tests once, in `quality`, which needs their coverage (`deskCoverage` in `ci/src/checks/deskTests.ts`); the `desk` group keeps the lint, the build, the budgets, the story references and the tests in real browsers (`--tested-in-quality`). `quality` runs them only when the change can touch the desk (`measuresDesk` of the plan): the tests read nothing outside `web/`, and the analysis of a pull request judges only its changed files. Until 29 December 2026 both groups ran them, and `quality` did so even for a change of C# alone, where they took 3 min 43 next to the .NET build. `main` measures the desk at every analysed merge, since that analysis replaces the coverage of the branch, and at night both groups run the tests: the project site reads the reports of `desk`. A pull request from a fork has no analysis, so its `desk` group runs them.

## Living documentation

The tests are named as rules a trader would state (`A_client_hitting_a_replaced_version_at_the_same_price_is_served`), so the rules of the platform are read from them instead of being written twice in Gherkin. The nightly run (or a run started by hand on `main`, or a release) publishes them on the [project site](https://riadmaouchi.github.io/PricingDemo/rules/): one section per context (Pricing, Quoting, Positions, Gateway, Desk …), one topic per tested subject, one line per rule with its outcome, the examples of a theory counted once, integration, contract and scenario tests marked as such, the mutation score of each context, and the commit that proved them, filtered as you type.

The site is Astro with Starlight (decision 0048), in `site/`: it also renders the OpenAPI documents of `api/` and shows every component in each state and theme (`/components/`, the reference pictures of `web/stories-visual`, each opening the component in the desk's Storybook, published under `/kit/`); its home, rules and quality pages are components fed by data, and its guides and decisions are the files of `docs/`, published as they are (`ci/src/projectSite.ts` takes the title from the first heading and points each link to the site page it names, or to the file on GitHub at the commit; the decisions index is built from the decisions themselves). The `documentation` job of each `ci` run of that kind starts the `living documentation` workflow with the number of its run, a night whose long mutation was cut included, since the test reports are complete by then (a run id can be given by hand: `gh workflow run living-documentation.yml -f run-id=<id>`): `ci/cli/projectSite.ts` reads the TRX reports of every .NET test project (`reports-quality`), the JUnit report of the desk (`reports-desk`) and the mutation reports, each project with its latest score of the scheduled runs of `main`, since a night mutates only the projects changed that day (`ci/cli/latestMutationReportsCommand.ts`), writes the content and the data of the site, and `astro build` makes the pages; the logic is tested by `ciModuleTests`, and the `static` group builds the site on every change (`projectSite`), so a broken page never reaches Pages. A renamed test renames its rule: there is nothing else to maintain. The same run writes two [shields.io endpoint](https://shields.io/badges/endpoint-badge) badges (`badges/rules.json`, `badges/mutation.json`, logic in `ci/src/projectBadges.ts`), read by the README, so its figures never go stale. `mise run site:dev` opens the site locally on the docs of the working tree. Gherkin (Reqnroll, playwright-bdd) is kept for the day a business reader must write or sign off scenarios.

The quality page of the site also draws how four measures move, one point per day: the mutation score, the coverage of `main`, the median wait of a pull request and the weight of the cockpit; below them, the answers of the APIs and the score of OpenSSF Scorecard. SonarCloud and GitHub keep the coverage and the waits, read again at each publication; nobody keeps the others, so the site publishes its own history (`history/quality.json`) and each publication adds its day to it. A history that cannot be read stops the publication, which would otherwise replace it with an empty one (`ci/src/qualityHistory.ts`).

The pictures of the Screens page are taken in CI, not on a workstation: the `site screens` workflow, started by hand, installs the platform with the simulated market, lets a client trade, photographs the cockpit and the client site (`web/site-screens`, `screensOfTheProjectSite`), films two short scenes turned into animated pictures (a client who buys, a trader who prices a request), and keeps them all as an artifact. They are looked at, then committed in `site/src/assets`. No price of a real venue is published this way.

## Concurrency testing with Coyote

Coyote rewrites the IL of the tested assemblies so that its scheduler decides every interleaving of the calls it controls (`Task`, `Monitor`, `TaskCompletionSource`…). It explores 300 interleavings per scenario.

| Scenario | Type explored | Property |
|---|---|---|
| Venue ticks recorded while publishing | `VenueSpotBook` | No tick lost nor published twice |
| Tickers recorded while chains are published | `OptionQuoteBook` | The latest ticker is never lost |
| Restamps recorded while publishing for liveness | `OptionQuoteBook` | The latest stamp is republished |
| Publishers racing to provision a topic | `TopicProvisioningCache` | Provisioned exactly once |
| Traders joining and leaving one chain | `OptionChainFeeds` | One upstream at a time, released by the last trader |
| Traders reading while updates are published | `OptionChainFeed` | Every trader ends on the latest board and never goes back |

The harness is strict: a run fails when Coyote reports a bug, an **uncontrolled invocation** (a concurrency API it cannot control) or judges the exploration incomplete (`TestReport.GetVerdict`, Coyote 1.8: paths cut short, no scheduling decision, an interrupted run, an assembly that was not rewritten). One exploration runs at a time in a process: two engines side by side break each other. Coyote does not control `System.Threading.Lock`, `Task.WhenAll(params ReadOnlySpan<Task>)`, `Task.WaitAsync`, `CancellationTokenSource.CancelAsync` nor `Task.Delay(…, TimeProvider, …)`: tested code uses `lock (object)`, its own `TaskCompletionSource`, `TimeProvider.CreateTimer`, `Cancel()` and `Unregister()` ([pitfalls](pitfalls.md#tests-and-ci)).

## Performance discipline

Every optimisation ships with a BenchmarkDotNet benchmark and before and after numbers in [benchmarks.md](benchmarks.md); no gain is claimed without a measurement. The allocation budget turns every benchmark into a regression test; a new budget is recorded with `node eng/benchmarkBudgetCommand.ts --record` and the reason is given in the change.

## CI with Dagger

The CI is one Dagger module ([`ci/src/index.ts`](../ci/src/index.ts)) that runs identically on a workstation and on any runner; the GitHub Actions workflow only calls it. A new kind of check becomes a Dagger function added to `checks`: `ci/src/index.ts` holds the entry points and the groups, and each check lives in its own file of `ci/src/checks`.

A pull request runs only the checks its files concern, the pipeline included (`ci/plan/pipelineChecks.ts`). The planner follows the imports of the files of each group (`checkFilesByGroup`): a change of `ci/src/checks/mutation.ts` or of a file it reads runs the mutation, one of the planner or of a command runs only the tests of the pipeline. What every group shares (`ci/src/index.ts`, the versions of the images, `ci.yml`, the Dagger engine) or a file no rule knows still runs every group. Before, any file of `ci/` or `.github/` ran the nine groups: 66 of the 360 commits of the week before 25 December 2026. The simulated platform no longer runs for a test or a story of the desk alone.

Two groups no longer wait for themselves. `platform` installs the cluster and its operators while the images of the platform build, then installs the platform (`helmfileApply`, one selector per step): the operators used to start only once the last image was pushed. The browser of the end-to-end tests (its image and `npm ci`, 31 s on 28 December 2026) is also prepared during the install. The `@smoke` tests run once on a pull request; their second pass (about 1 min 20), which shows a test that passes only sometimes, runs every night (a merge does not run this group). The mutation of the desk is a group of its own (`desk-mutation`), next to the desk tests instead of after them on the same runner. The images of the services share one compilation (`deploy/base-images/services.proj`): each service was published on its own, which compiled 63 projects 156 times (check of #594, 25 December 2026) and took about six of the eighteen minutes of `platform`; each image is now made from that build without compiling again, with the same files.

```mermaid
flowchart LR
    subgraph checks
        direction TB
        b[build] --- u[unit-tests] --- g[grain-tests] --- c[concurrency-tests] --- i[integration-tests]
        m[mutation-tests] --- wm[web-mutation-tests] --- ba[benchmark-allocation-budget]
        f[code-format] --- ci[code-inspection] --- mm[migrations-match-the-model]
        oa[open-api-lint] --- ob[open-api-breaking-changes] --- pl[proto-lint] --- pb[proto-breaking-changes]
        hl[helm-lint] --- hu[helm-unit-tests] --- dc[deployment-checks]
        w[web-checks] --- ws[web-security-headers]
        s[scan-images] --- da[dependency-audit] --- ss[secret-scan] --- sa[static-analysis] --- kc[kubernetes-config-scan]
    end
    checks --> release
    release --> hit[helm-install-test]
    release --> pub[publish-signed-images<br/>ghcr.io, cosign keyless, SBOM, provenance, VEX]
    release --> charts[publish-helm-charts]
```

On GitHub, `checks` runs as one job per group (`checkGroup`: `quality`, `concurrency`, `mutation`, `desk`, `images`, `deployment`, `contracts`, `static`, `benchmarks`), planned from the changed paths by `ci/plan/ciPlan.ts` ([decision 0023](decisions/0023-ci-matrix-within-free-minutes.md)): mutation follows the diff (changed C# files for Stryker.NET, the incremental baseline kept in the Actions cache for the desk, written every night on `main` so each pull request mutates only its own changes), after a merge `main` runs only `build`, `quality` and `images` and the night runs the other groups ([decision 0043](decisions/0043-main-runs-the-tests-the-night-runs-the-rest.md)), InspectCode runs when C# or its rules change, benchmarks run weekly. Integration tests run against a Docker engine started as a Dagger service.

The `platform` group pulls the images that the night published under their content tag instead of rebuilding them, and builds only those it does not find ([decision 0044](decisions/0044-platform-images-reused-by-their-content.md)).

Test projects are discovered from their name: `*.Tests` are unit tests, `*.IntegrationTests` and `*.ContractTests` need containers; a new test project needs no CI change. The complete list of functions is in [commands.md](commands.md#dagger).

### On the workstation

The Dagger engine runs in the Podman machine. `mise run ci:integration` runs integration tests as CI does, against a Docker engine started inside Dagger, since Dagger cannot relay `docker start` through a forwarded socket. Do not run Dagger while images build or a delivery runs: the machine has 12 GB.

## Mutation of the grains and the gateway (17 December 2026)

Measured for the first time on whole projects (audit 2026-12-03, I13). Each target joins the pipeline with a floor at its measured score, so it cannot decrease, and the floor is raised as tests kill the surviving mutants, up to 80.

| Project | Score | Survived | Floor (`breakAt`) |
|---|---:|---:|---:|
| Gateway | 49.79 % | 145 | 49 |
| Quoting.Grains | 49.42 % | 142 | 49 |
| Pricing.Grains | 35.86 % | 123 | 35 |

The grain projects are exercised through the two-silo `TestCluster`: Stryker runs the covering cluster tests per mutant (about 40 minutes per project on a runner).

Measured again on 19 December 2026 by a full run of `main` (run 50512909280), and the floors raised to the new scores:

| Project | Score | Survived | No coverage | Floor (`breakAt`) |
|---|---:|---:|---:|---:|
| Gateway | 68.78 % | 177 | 119 | 49 → 68 |
| Quoting.Grains | 54.37 % | 162 | 26 | 49 → 54 |
| Pricing.Grains | 37.27 % | 170 | 0 | 35 → 37 |

Measured on 21 December 2026 by the weekly run of `main` (run 50779201854): Gateway 75.89 % (828 detected, 174 survived, 89 without coverage). Two kinds of survivors are not missing tests, so the score of the Gateway's own code is 86.95 %:

- 87 survivors sit in static field initializers (`TraderBoardMeasures.All`, `GatewayAuthenticationOptions.DefaultScopes`, `QuoteStreamMessages.DecisionsTheClientSees`): the report marks them `static` with no covering test, since a static initializer runs once per test process, although tests assert every one of those values. A pull request whose tests change the subject `TraderBoardMeasures.cs` or `GatewayAuthenticationOptions.cs` therefore scores about a third on that file alone; test such values from a test file named after another subject.
- 52 mutants without coverage are in `Program.cs`, the composition of the host, which pull requests never mutate.

Ten survivors without such an excuse were killed by tests (client board without a redistribution licence, screen mid of a single-leg package, client tiers missing from saved rules, a delta naming only its own changes, the tick tolerance of a measure that does not follow the tick, the desk quoting of a desk that never traded), which brings the whole-project estimate to about 76.8 %, and the Gateway floor is raised from 68 to 74.

Every other target is above 80 (Instruments.UseCases 84.93, Pricing.Entities 87.67, Positions.UseCases 87.50, Positions.Entities 89.86, Pricing.UseCases 93.43, MarketData.Entities 96.34, PricingParameters.UseCases 96.77, MarketData.UseCases 97.20, Quoting.Entities 97.58).

The weekly run of `main` on 21 December 2026 (run 50779201854) measured Quoting.Grains at 64.10 % (341 detected, 191 not) and Pricing.Grains at 54.51 % (151 detected, 126 not). Every survivor below was checked by applying the mutant by hand and running its tests:

- Quoting.Grains: two survivors of the report are already killed by tests merged after the run (the dollar delta of a delta-hedged request, mark-outs missing from a settled request), and seven more by new tests (the message of a leg direction that is neither buy nor sell, a traded request that keeps showing what its trade was priced with, the vega of a calendar summed over both expiries, a configured rule without an underlying, the decisions a journal keeps once its last one is found in the request). Estimate (341 + 9) / 532 = 65.8 %, floor 54 → 65.
- Pricing.Grains: five survivors of the contracts mapping (expiry holds, the right of a put through every mapping) and nine of the desk marks grain (small, large and expired changes counted for their underlying, an expiry keeping its twenty latest revisions). Estimate (151 + 14) / 277 = 59.6 % by hand, but only the five mapping kills are certain to count: Stryker's Microsoft Testing Platform runner reports as survivors mutants that grain tests run through the two-silo cluster do kill when applied by hand (`UnderlyingGrain` line 209, negated, fails `Option_quotes_from_two_active_feeders_keep_the_newest_quote_of_each_option` yet is reported as survived). The floor is set on what Stryker will count, (151 + 5) / 277 = 56.3 %: 37 → 56.

What is left in the grains is mostly the request and chain grains (`QuoteStreamGrain`, `QuoteBlotterGrain`, `OptionChainGrain`, `UnderlyingGrain`), reached only through the two-silo cluster. More tests there will not move the score until the measure itself is fixed: `vstest` is no option (xUnit v3 runs only on the Microsoft Testing Platform), so Pricing.Grains is mutated with `--coverage-analysis perTestInIsolation` (`coverageAnalysis` of its target in `ci/mutation-targets.json`, written into a Stryker config file the run passes with `--config-file`, since the command line has no such option; `strykerConfigOf`, `strykerOptionsOf`): the coverage of each test is captured in a process of its own, so a cluster or a static field set up by an earlier test no longer hides which mutants it covers; the mutants themselves reuse a test process, started again after a timeout. Stopping a mutant at its first failed test (`xUnit.stopOnFail`) was tried on 25 December 2026 on 48 mutants of `QuoteStreamGrain` and left out: a quarter less time, but a score of 70.83 % instead of 75.00 %. Quoting.Grains runs in isolation too since the hedge order grain (#479), whose pull request measured kills of the cluster tests not counted under per-test coverage (removing the call that starts the slicing, which the TWAP test cannot survive, was reported as a survivor attributed to a test of the desk halt). The weekly run measures both against the report of 21 December; if the hand-proven kills count there, the other grain targets move to it and their floors are re-based on that measure.

Mutated whole on the night of 29 December 2026, `Pricing.Grains` scored 80.39 % (241 killed, 9 timed out, 61 survived; 77.5 % without counting the timeouts) and the gateway 77.72 % (1,379 killed, 6 timed out, 284 survived, 113 without coverage): their floors go from 56 to 75 and from 74 to 76. `Quoting.Grains` keeps 65: that run was cut at 210 minutes before it had finished, both grain projects still sharing one runner; each now has its own.

## Flaky tests looked for every week

The weekly `stability` group (`stabilityTests` in `ci/src/checks/stability.ts`) runs every unit and grain test project three times on the same build and compares the TRX reports of the repetitions (`unstableTestsOf`, `stabilityReport` in `ci/src/testReports.ts`): a test that fails in some repetitions only is flaky, one that fails in all of them is broken, and either fails the group with its name, so the watches issue lists it before it fails a pull request. `dagger call stability-tests --repetitions=5` runs it by hand.

## Reproducible builds checked every week

The weekly `stability` group also publishes every service twice from the same commit, the second time with nothing reused from the first (`reproducibleServiceBuilds`), and compares the digests of what `dotnet publish` produced (`reproducibilityVerdict` in `ci/src/reproducibility.ts`); a service whose two builds differ fails the group with both digests. The chiseled base is left out on purpose: it is cut again from the Ubuntu archive every day, so its digest changes with the archive, not with our code. Two publications run at a time: started all at once next to the tests, they took the runner down.

The shadcn components vendored in `packages/desk-kit/src/components/ui` are not mutated, like generated code: they are not ours (lint is relaxed there for the same reason). Moving the desk into workspaces (decision 0050) brought their 112 survivors into the score of a pull request for the first time; the decision to leave them out was taken with the maintainer on 23 December 2026.

On a pull request, a changed .NET source is mutated on the lines it changed only (`git diff -U0` against the base, read by `ci/plan/changedLines.ts`, passed to Stryker.NET as `--mutate **/File.cs{first..last}`, the character positions of those lines, `mutatePatternOf`); a source named by a changed test (`FooTests.cs` for `Foo.cs`) or without line information is still mutated whole. A test file that only receives new lines cannot lower the score, so it no longer has its subject mutated whole (`testsOnlyAddedToOf`): on #579, two changed lines of `QuoteStreamGrain` and eleven lines of tests had 306 mutants tested for 40 minutes, 246 of them for the tests. A new test file counts only when no test file disappears, since it may be a renamed one. Grain projects, whose mutants run a test cluster, get every process of the runner when they are the only ones, the other projects ending minutes before them (`mutationSessionsOf`). Touching a grain used to mutate the whole file in isolation (about 140 mutants of `QuoteBlotterGrain` for a one-line change, 12 to 17 minutes); main, the nightly and the weekly runs still mutate every project whole.

What a pull request leaves out is checked the next night: every .NET project changed on `main` since the last night (26 hours, so a late run leaves no gap) is mutated whole, composition files and unchanged lines included (`nightly` in `ci/plan/ciPlan.ts`). A gap in the tests is therefore known within a day rather than at the weekly run; the whole solution, mutated on Monday, took 118 minutes on 21 December 2026, within the 210 of the job. When a grain project is mutated whole, at night or every week, it has a runner of its own (`mutation-pricing-grains`, `mutation-quoting-grains`, named by `ownGroup` in `ci/mutation-targets.json`).

The desk follows the same rule on a pull request (`deskFilesWithChangedLines`): a changed desk source is mutated on its changed lines (`strategies.ts:35-39`), its test receiving only new lines or not changing at all; a source whose test loses or changes a line is mutated whole, even when the source itself did not change. An unchanged source whose test only receives new lines is not mutated at all (agreed with the maintainer on 27 December 2026): #651 tested 1,524 mutants for 31 minutes, most of them in three files whose tests had one to six more lines. Stryker JS keeps only the mutants that lie entirely within those lines. The desk group of #580 tested 1,062 mutants for 21 minutes for some thirty changed lines in nine files; by lines, its files hold 221 mutants instead of 1,450. The nightly and weekly runs still mutate the whole desk, shared between four runners (`whole desk mutation`), then merged into one report and one score.

Pull requests inspect from a cache of `main`, rebuilt from nothing every night and brought to each merge by the `build` job, on the solution it has just compiled. With the cache of the night alone, a pull request analysed 845 files again in the morning and 1,517 after 16 merges (28 December 2026), and `contracts` slowed down with the day. Refreshing the cache never fails `main`.

InspectCode leaves generated sources out (`--exclude`: `obj/`, `*.g.cs` of the Orleans, System.Text.Json and logging generators, `*.Designer.cs`, `*.generated.cs`, EF migrations): `--include` only filters the report, so a pull request naming five files still analysed the 1,525 files of the solution, 499 of them generated (#505, 23 December 2026).

The images of main are published under their content after every push to main as well as at night (`ci-images`, idempotent: an image already published is skipped). Published at night only, they matched a pull request only until main moved: on 23 December 2026 the platform group of #500 found none of its 12 images and rebuilt them all, about 9 of its 15 minutes.
