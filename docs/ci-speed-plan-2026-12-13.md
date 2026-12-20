# CI speed plan — 13 December 2026

Second plan after `ci-improvement-plan.md` (7 December). That plan made the CI green and cut it into groups; this one makes a pull request verdict fast. Every number below was measured on the GitHub runs of 11 and 12 December (public repository, `ubuntu-latest` with 4 vCPU and 16 GB); estimates are marked as such and are proven or dropped by the measurement that closes each step.

## 1. Where we are

Wall clock of the last 30 runs: 7 to 10 minutes for most pull requests, 28 to 35 minutes as soon as the desk or the pipeline changes. On a public repository runner minutes are free; what costs is the wall clock of the slowest job, which is the time before a change can merge.

| Group | Duration | Where the time goes |
|---|---|---|
| `desk` | 27.7 to 34.3 min | Stryker JS mutates 2,107 mutants from scratch: "No incremental result file found" |
| `concurrency` | 11.7 to 13.5 min | 9 Coyote scenarios, 300 iterations each, one after the other: 10 min 4 s; build and restore 2 min 20 s |
| `quality` | 7.0 to 10.2 min | Unit, integration and contract tests with coverage, then the Sonar analysis (2 min 30 s); integration tests start only once every unit test project has finished |
| `contracts` | 5.3 to 5.5 min | InspectCode on the whole solution |
| `integration` | 5.3 to 5.4 min | Docker engine service and containers (about 2 min each), tests |
| `images` | 4.3 min | Three `dotnet publish` at a time, about 95 s each |
| `deployment`, `dotnet`, `static`, `mutation` | 1.3 to 4.4 min | — |

Fixed cost paid by every .NET job before its first check (measured on `concurrency`):

| Step | Duration |
|---|---|
| Dagger engine image loaded from the Actions cache | 10 s |
| Dagger module loaded (TypeScript type definitions, then the module) | 45 s |
| `dotnet tool restore` and `dotnet restore --locked-mode` (empty NuGet cache) | 45 s |
| `dotnet build -c Release` of the solution | 1 min 17 s |
| **Total** | **about 3 min** |

## 2. What the measurements say

1. **The desk mutation baseline never exists on `main`.** A pull request restores `desk-mutation-<pr>/merge-*`, then `desk-mutation-main-*`. No run ever saves the second key: a push to `main` plans no desk mutation (`after_merge` sets `mutatesDesk` to false), and the weekly run has not happened since the repository went public. So the first run of every pull request that touches `web/` or the pipeline mutates the whole desk (30 minutes). The 25 caches of the repository confirm it: only `desk-mutation-<pr>/merge-*` keys. GitHub also scopes a cache written by a pull request to that pull request alone, so pull requests can never feed each other; only `main` can feed them all.
2. **Coyote scenarios run in series on a 4-vCPU runner.** They are 9 facts of one xUnit class; xUnit runs a class sequentially. Each scenario is CPU-bound and independent.
3. **Test batches wait for their slowest member.** `testedInParallel` runs 4 projects, waits for all 4, then starts the next 4; `qualityAnalysis` then waits for every unit project before starting the containerized ones, although they use a separate Docker engine.
4. **Half the desk test time is the DOM environment.** Vitest reports 41 s for 41 files, 47 % of it building `jsdom`; 22 of the 41 test files never touch the DOM. Stryker JS runs these tests again for every mutant, so the desk environment cost is paid thousands of times in mutation.
5. **The fixed 3 minutes per .NET job runs in parallel jobs**, so it adds runner minutes (free here) but only 3 minutes of wall clock. It matters less than items 1 to 4.

## 3. What the reference projects do

| Practice | Reference | What we take |
|---|---|---|
| Main keeps the baseline, pull requests compute only their difference | Stryker incremental mode ("on a pull request you are interested in changes since the last run on the main branch"); Google TAP runs what a change can affect before submit, and everything after | The desk baseline is written by `main`; a pull request mutates only its changed mutants |
| Short exploration on every change, long exploration off the critical path | Coyote documentation: some bugs only show after 100,000 iterations or another strategy, run in the background | Pull requests keep 300 iterations per scenario, in parallel; a nightly run explores 10 times more |
| Build once, run many | dotnet/runtime builds its test host once and hands it to every Helix work item | Kept for later (step 4): it saves runner minutes, not wall clock |
| Shards of independent, deterministic tests | dotnet/runtime and Helix: shards cannot split a test class, so independent scenarios live in their own class | One class per Coyote scenario, or one process per scenario |
| DOM environment only where needed | Vitest performance guide: `node` environment for non-DOM tests (projects), `happy-dom` costs less than `jsdom` | A `node` project for the 22 DOM-free desk test files |
| Merge queue | GitHub merge queue (`merge_group` event) for repositories where many changes merge at once | Not adopted: one author, auto-merge already waits for the required check; a queue would add a second full run |
| Persistent build cache across runners | Dagger Cloud cache, Depot (persistent engine volume) | Not adopted: both are paid, Depot is deprecating its Dagger engine support, and self-hosted runners stay out of a public repository |

## 4. Work, in order

Each step is one pull request, proven by the durations of its own run and of the next runs of `main`, recorded in the table of section 6.

### Step 1 — Desk baseline written by `main` (expected: desk 30 min → 3 to 6 min, estimate)

| # | Action |
|---|---|
| 1.1 | A push to `main` that changes `web/` (or the pipeline) runs the incremental desk mutation and saves `desk-mutation-main-<sha>`; `after_merge` keeps `mutatesDesk` for those changes |
| 1.2 | Pull requests restore their own key, then the newest `desk-mutation-main-*` (already the restore order) |
| 1.3 | The planner moves from `eng/ci_plan.py` to `ci/plan/ciPlan.ts` (rule: a script of `eng/` that is touched moves to TypeScript), its tests to `ci/test/ciPlan.test.ts` run by `ciModuleTests`; a test covers the merged desk change |
| 1.4 | A pull request mutates only the desk sources it changes (`--mutate`), a pipeline change one canary file; `main` and the weekly run mutate the whole desk from the baseline |
| 1.5 | Measured: desk duration of a pull request touching one desk file, before and after |

Risk: a baseline older than the branch point marks more mutants as changed; the run stays correct, only slower.

### Step 2 — Coyote scenarios in parallel (expected: concurrency 13 min → 5 min, estimate)

| # | Action |
|---|---|
| 2.1 | Measure each scenario alone (duration per scenario, explored paths) |
| 2.2 | Run the scenarios in parallel processes, balanced on the measured durations, within the 4 vCPU; keep 300 iterations on pull requests, so the guarantee of a pull request is unchanged |
| 2.3 (done: the weekly run explores 3,000 iterations with the probabilistic strategy, `CONCURRENCY_EXPLORATION_STRATEGY`) | Nightly or weekly deep run: 3,000 iterations and the probabilistic strategy, result written to the watches issue |
| 2.4 | `ExploredTypesTests` and the test count check still read the count of every process |

Risk: two Coyote engines in one process share static state; separate processes avoid the question.

### Step 3 — No barrier between test projects (expected: quality 10 min → 7 min, estimate)

| # | Action |
|---|---|
| 3.1 | `testedInParallel` becomes a pool: a project starts as soon as a slot frees, longest projects first (durations from the previous TRX results, or a fixed order kept in the module) |
| 3.2 | Unit and containerized projects run at the same time in `qualityAnalysis` |
| 3.3 | Pure ordering logic in its own file, tested by `ciModuleTests` |

### Step 4 — Desk tests without a DOM when they need none (expected: desk tests 41 s → about 25 s, and every mutant faster, estimate)

| # | Action |
|---|---|
| 4.1 | Two Vitest projects: `node` for the DOM-free files, `jsdom` for the others; `testSetup.ts` split accordingly (the frozen clock stays in both) |
| 4.2 (done 20 December 2026: measured, `jsdom` kept, see benchmarks.md) | Measure `jsdom` against `happy-dom` on the DOM project before choosing; keep `jsdom` if any test changes behaviour |
| 4.3 | Stryker JS `concurrency` follows the runner (4 in CI, 3 on the Mac) |

### Step 5 — Fixed cost of .NET jobs (expected: 1 to 2 min per job, estimate; runner minutes mostly)

| # | Action |
|---|---|
| 5.1 | NuGet packages restored from the Actions cache (key: every `packages.lock.json`), handed to Dagger as a directory; measured against the current empty cache volume |
| 5.2 | Only if 5.1 is not enough: build once (step 2.3 of the previous plan), measured first, since a silent rebuild in each job would erase the gain |

### Step 6 — Keep it fast

| # | Action |
|---|---|
| 6.1 | `ci/stage-budget.json`: target duration per group (desk 8 min, concurrency 6, quality 8, others 6); the weekly watch reports the median of the week and names the group above its budget |
| 6.2 | The job summary prints the duration of each check of a group, so the slow one is read without the log |

## 5. Expected result

| | Today | After steps 1 to 4 (estimate) |
|---|---|---|
| Pull request touching .NET code | 13 min (concurrency) | 7 to 8 min (quality) |
| Pull request touching the desk | 28 to 34 min | 7 to 8 min |
| Pull request touching the pipeline | 35 min | 8 to 10 min |
| Guarantees | — | Unchanged on every pull request; deeper Coyote exploration at night |

## 6. Measurements

Runs of 13 to 15 December 2026, GitHub-hosted runners (4 vCPU).

| Step | Run before | Run after | Group | Before | After |
|---|---|---|---|---|---|
| 1 | 48957426749 | #65 | desk, pipeline or small desk change | 34.3 min | 2.4 min |
| 2 | 48957426749 | #70 | concurrency | 13.5 min | 3.8 min |
| 3 | 48957426749 | #70 | quality | 10.2 min | 6.6 min |
| 4 | 48957426749 | #66 | desk tests | 41 s | not measured apart (inside the desk group) |
| 5 | — | — | fixed .NET cost | about 3 min | not done: under a minute per job, off the critical path |

What the steps found on the way:

- **Coyote** (#70): two scenarios took about 4 minutes each because `TopicProvisioningCache` used a `Lazy<Task>` whose lock Coyote does not control; iterations blocked until the deadlock monitor fired and were dropped. The 9 scenarios now explore in 3 seconds, with potential deadlocks reported as bugs.
- **Groups** (#80): `dotnet` and `integration` are folded into `quality`, which already built and tested everything: one build, one Docker engine and one set of image pulls fewer per pull request.
- **Desk mutation of a change** (#87, #92): related mode ran 28 of 409 tests and the incremental baseline kept old results; re-measured from scratch, the grids scored 11 % and 41 %. They are now tested (90 % and 91 %) and the weekly run mutates the desk without the baseline. A pull request that touches the two grids mutates about 500 mutants (14 minutes); a pull request that touches a small desk file stays within a few minutes.
- **Reports** (#76, #81): every group publishes its test reports, a summary in the job, and the findings of its scanners in code scanning.

Wall clock of a pull request now:

| Change | Before | After |
|---|---|---|
| .NET code | 13 min (concurrency) | about 7 min (quality) |
| Pipeline | 35 min (desk) | about 8 min (quality) |
| A small desk file | 28 to 34 min | a few minutes |
| The two grids of the desk | 28 to 34 min | about 16 min (their mutation) |

## Sources

- [Stryker: announcing incremental mode](https://stryker-mutator.io/blog/announcing-incremental-mode/)
- [Stryker.NET: `since` and `with-baseline`](https://www.github.com/stryker-mutator/stryker-net/discussions/2860)
- [GitHub: dependency caching, cache scopes of pull requests](https://docs.github.com/en/actions/reference/workflows-and-actions/dependency-caching)
- [GitHub: managing a merge queue](https://docs.github.com/en/enterprise-server@3.17/repositories/configuring-branches-and-merges-in-your-repository/configuring-pull-request-merges/managing-a-merge-queue)
- [GitHub-hosted runners: hardware of public repositories](https://docs.github.com/en/actions/reference/runners/github-hosted-runners)
- [Memon et al., Taming Google-Scale Continuous Testing (ICSE-SEIP 2017)](https://research.google/pubs/taming-google-scale-continuous-testing/)
- [Google Testing Blog: efficacy of presubmit](https://testing.googleblog.com/2018/09/efficacy-presubmit.html)
- [Coyote: testing iterations](https://microsoft.github.io/coyote/ref/Microsoft.Coyote/Configuration/WithTestingIterations) and [failure detector sample](https://microsoft.github.io/coyote/samples/actors/failure-detector)
- [Vitest: improving performance](https://vitest.dev/guide/improving-performance)
- [Meziantou: sharding .NET test projects](https://www.meziantou.net/split-dotnet-test-projects-into-shards-with-meziantou-shardedtest.htm)
- [Dagger: caching](https://docs.dagger.io/reference/configuration/cache) and [Depot: Dagger integration](https://depot.dev/docs/github-actions/integrations/dagger)
- [dotnet/msbuild#10021: building the runtime tests in their own job](https://github-redirect.dependabot.com/dotnet/msbuild/issues/10021)
