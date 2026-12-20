# CI improvement plan — 7 December 2026

Plan to turn the CI into a fast and dependable one. Measurements come from the GitHub runs of 3 and 7 December; estimates are marked as such.

## 1. Where we are

No run of `main` has been entirely green since the matrix exists.

| Measure | Value |
|---|---|
| Weekly full run | 3 h wall clock, about 240 runner minutes, red |
| Runner minutes per month for the schedule alone | about 1,000 of the 2,000 free minutes |
| Cold start of every job | about 2 min freeing the disk, then the Dagger engine, the SDK image and a NuGet restore: 4 to 5 min before the first check |
| Solution compiled | 4 times per run (`dotnet`, `integration`, `mutation`, `static`), in Debug and in Release |
| `static` | 2 min to 20 min depending on InspectCode |
| `mutation` (whole solution) | 2 h 25 to 3 h |
| `desk` with a cold mutation baseline | 1 h |

Causes of the red runs, read in the logs:

| Failure | Kind |
|---|---|
| A new Low advisory on a development dependency (`minimatch`) | The outside world changed, not the code |
| HIGH CVEs in the Keycloak base image, red for days | The outside world changed |
| Desk tests with literal expiries read the real calendar and expired on 4 December | Test not hermetic |
| Runner disk full after the clean-up was removed from `static` | CI change pushed without running it |
| Allocation budget not recorded after the desk fair | Check too slow to be run before pushing |
| Trade tracing race, InspectCode finding, migration test | Real defects, found late because the checks take an hour |

Two structural problems follow.

1. **Gates and watches are mixed.** A gate depends only on the commit; a watch depends on the world (advisory databases, base images). Today a watch that turns red blocks unrelated work and hides the gates behind it.
2. **Groups are cut by tool, not by feedback time or by shared work.** A 20-second lint waits behind a 10-minute inspection in the same job, and four jobs each rebuild what one could build once.

One constraint found while writing this plan: branch protection and rulesets are not available on a private repository of a free GitHub account, so a required status on `main` needs GitHub Pro, a public repository, or a convention enforced on the workstation.

## 2. Target design

### Principles

- **Gates are hermetic.** Same commit, same verdict, whatever the day. Frozen clocks, pinned tools, no live database of advisories in a gate.
- **Watches never block a change that did not cause them.** They run on a schedule and keep one issue up to date; they become a gate only for a change that touches dependencies or images.
- **Build once, test in shards.** One job compiles; test jobs download the compiled output.
- **Stages by feedback time**: seconds, then minutes, then asynchronous.
- **Only what a change can affect runs**, decided from the project reference graph, not from folder prefixes.
- **The pipeline has a budget**, like allocations: a stage that outgrows its time fails the weekly health report.

### Stages

```mermaid
flowchart LR
    plan[plan<br/>affected projects, 10 s] --> quick
    plan --> build
    plan --> desk
    quick[quick<br/>no compilation, under 3 min]
    build[build once<br/>Release, analyzers, artifact] --> unit[unit and grains]
    build --> conc[concurrency]
    build --> integ[integration<br/>one shard per project]
    build --> contracts[contracts and migrations]
    build --> mutdiff[mutation of the diff]
    desk[desk<br/>types, tests, bundle, headers] --> deskmut[desk mutation, incremental]
    plan --> deliver[delivery<br/>images build, chart, policies]
    unit & conc & integ & contracts & mutdiff & quick & deskmut & deliver --> verdict[checks]
    watch[watches, daily<br/>advisories, image CVEs, signatures] -.-> issue[one tracking issue]
    deep[deep, nightly on the workstation<br/>full mutation, benchmarks, inspection, time travel] -.-> issue
```

| Stage | Content | Target (estimate) |
|---|---|---|
| `plan` | Affected projects from the `.csproj` reference graph, affected desk, affected chart; emits the matrix | 10 s |
| `quick` | Whitespace and import order, Biome, proto lint, Spectral, gitleaks, Semgrep, Helm lint and unit tests, tool tests, workflow lint; no .NET compilation, no disk clean-up | under 3 min |
| `build` | One Release build with analyzers as errors (style included), OpenAPI documents checked against `api/`, compiled output published as an artifact | 5 min |
| `unit`, `concurrency`, `integration[project]`, `contracts` | Download the artifact, run with `--no-build`; integration is one shard per affected project against the Docker engine service | 3 to 6 min each, in parallel |
| `mutation of the diff` | Stryker.NET on changed files with its baseline kept in the Actions cache; desk incremental baseline likewise | 2 to 10 min |
| `desk` | Types, unit tests, build, bundle budget, security headers | 4 min |
| `delivery` | Image builds, Kubernetes configuration scan, deployment checks; only when sources, Dockerfiles or `deploy/` change | 8 min |
| `watches` | OSV, Trivy on published images, NuGet and npm advisories, signatures; daily; one issue updated, closed when green | 5 min a day |
| `deep` | Full mutation, benchmarks and allocation budget, full InspectCode, time travel; nightly on the workstation with a warm cache, verdict written to the tracking issue | no runner minute |

Expected effect (estimate): first verdict in under 3 minutes instead of 10 to 20, complete verdict of a pull request in about 12 minutes of wall clock, monthly schedule cost from about 1,000 to about 150 runner minutes.

## 3. Work, in order

### Step 0 — Green again (in progress)

| # | Action | State |
|---|---|---|
| 0.1 | Free the runner disk for `static` again | done, to be proven by the next run |
| 0.2 | Freeze the calendar of every desk test (`deskTestInstant`) | done, 397 of 397 |
| 0.3 | `minimatch` 11.0.10 | done |
| 0.4 | Allocation budget recorded for the desk fair columns, measured and documented | done |
| 0.5 | Job timeouts; `mise run ci:group <group>` runs a job locally as CI does | done |
| 0.6 | Run the touched groups locally before pushing | `static` locally, the others on the pull request |

### Step 1 — Stop the bleeding (1 day)

Done on 7 December except 1.3 (hook: the provenance check of lefthook fails in mise) and 1.5: run cancellation, watches split from gates with a daily workflow and one issue, canary mutation for pipeline and dependency changes, actions pinned by digest, least privilege per job, pull request template, Dependabot alerts, squash merges.

| # | Action |
|---|---|
| 1.1 | `concurrency` per branch with `cancel-in-progress`: a new push cancels the run it replaces (runs were cancelled by hand four times on 3 December) |
| 1.2 | Split gates from watches: `dependencyAudit` and `scanImages` leave the gates, run daily, and maintain one issue; they stay gates for changes to lock files, `Directory.Packages.props`, Dockerfiles and base image tags |
| 1.3 (done: `mise run workstation:hooks` installs it; `eng/prePush.ts`) | Work through pull requests; a pre-push hook (pinned in `mise.toml`) runs `quick` locally and refuses a direct push to `main` |
| 1.4 | Decide how `main` is protected (see decisions) |
| 1.5 | Job summary per check: name, duration, verdict, first failing lines, so a failure is read without downloading 500 KB of log |

### Step 2 — Recut the pipeline (3 days)

| # | Action |
|---|---|
| 2.1 | Planner on the reference graph: `eng/ci_plan.py` reads the `.csproj` files, returns affected projects and test projects, and a dynamic matrix for integration shards |
| 2.2 | `quick` stage without compilation |
| 2.3 | `build` once: Dagger exports the compiled workspace, test stages import it; Debug builds disappear from CI |
| 2.4 | Test stages with `--no-build`, test results published (TRX) and summarised |
| 2.5 | NuGet and npm packages kept in the Actions cache and handed to Dagger as a directory, keyed by lock files; 229 KB of the 10 GB cache are used today |
| 2.6 | Stryker.NET with a disk baseline in the Actions cache, so .NET mutation is incremental like the desk |
| 2.7 | `checkGroup` and `checks` keep working on the workstation: stages are Dagger functions, the workflow only wires them |

### Step 3 — Deep checks off the paid path (2 days)

| # | Action |
|---|---|
| 3.1 | `mise run ci:deep`: full mutation, benchmarks, full inspection on the workstation with the warm Dagger cache; verdict and durations written to the tracking issue through `gh` |
| 3.2 | Time travel: the unit suites run once with the clock moved a year ahead (frozen clocks make it a no-op; a literal date that expires fails here, before it fails for everyone) |
| 3.3 | The GitHub schedule keeps only the watches and one full gate run a week |

### Step 4 — Keep it fast (1 day, then continuous)

| # | Action |
|---|---|
| 4.1 | Pipeline budget: `ci/stage-budget.json` holds the target duration of each stage; the weekly health report compares the median of the week and names the stage that outgrew it |
| 4.2 | Health report in the tracking issue: runner minutes of the month against the 2,000, slowest checks, failures classified as defect, drift or infrastructure |
| 4.3 | A test that fails then passes on retry is reported as flaky with its name, never silently retried |
| 4.4 | Decision record replacing 0023 once the design is in place |

### Step 5 — Typed tooling (continuous)

No new shell or Python script. Pipeline logic lives in Dagger functions with pure logic tested by `ciModuleTests`; the 28 shell scripts of `eng/` move to TypeScript when they are touched, the ones deliveries and CI use first.

## 4. Decisions

Taken on 7 December: D1 stay free (pull requests by discipline, hook when available); D2 advisories as watches; D3 deep checks at night on the workstation.

| # | Decision | Options |
|---|---|---|
| D1 | Protection of `main` | GitHub Pro (4 dollars a month, required status and pull requests enforced by GitHub); or stay free with the pre-push hook and the discipline of pull requests (nothing enforced server side) |
| D2 | Advisories as watches | Today a new advisory fails the build of everyone (`NuGetAudit` as error, OSV in `static`). Proposed: error only for changes that touch dependencies, daily watch otherwise. This relaxes the rule "audit of transitive packages fails the build" for unrelated changes |
| D3 | Deep checks | Workstation at night (free, the Mac must be awake) or a self-hosted runner on the workstation (verdict in GitHub, an agent to keep running) |

## 5. Risks

- Build once relies on moving compiled output between Dagger containers; if paths or timestamps trigger rebuilds, tests rebuild silently and the gain disappears. Measured in 2.3 before the other stages depend on it.
- Mutation of the diff misses a test removed for another file; the nightly deep run covers it and reports the next morning.
- The workstation is not always on; the weekly full gate run on GitHub stays as the safety net.
