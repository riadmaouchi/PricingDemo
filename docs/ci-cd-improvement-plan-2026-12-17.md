# CI/CD improvement plan (17 December 2026)

What the earlier plans delivered ([ci-improvement-plan.md](ci-improvement-plan.md), [ci-speed-plan-2026-12-13.md](ci-speed-plan-2026-12-13.md), [release-plan-2026-12-15.md](release-plan-2026-12-15.md)) and what the work of 17 December showed is still missing. Each item says what happened, what to change and how it is proven.

## 1. Where we are

| Measure | Value |
|---|---|
| Successful pull request run, last 15 | median 8 min, longest 25 min |
| Full run (weekly, by hand, on a release tag) | mutation group up to 3 h 30 |
| Releases | release-please, images signed and attested on GHCR, 0.3.0 published |
| Delivery | The workstation only; staging and production render but run nowhere |
| Published reports | Living documentation and badges on GitHub Pages |

What works and stays: one Dagger module identical on a laptop and on a runner, groups planned from the changed paths, gates separated from daily watches, reports kept on failure, pinned images and actions, a stage budget watched every day.

## 2. What went wrong on 17 December

| Event | Cause | Section |
|---|---|---|
| `main` stopped compiling and every open pull request went red | Two pull requests, each green, met at merge (a test and a signature); checks run on the head of a branch, not on its merge with `main` | 3 |
| The badge of `main` went red six times on the SonarCloud gate | A merge analysed `main` with the tests of the changed projects only (fixed by #179) | done |
| A new CI module file failed only in Dagger | The test container copied a list of files (fixed, the whole `ci/src` is copied) | done |
| A desk test timed out only under coverage | Lazy panels loaded slower under instrumentation (fixed, preloaded in tests) | 4 |
| The Pages deployment failed twice | The artifact list lags behind the upload (fixed, the workflow waits) | done |
| Failure logs unreadable while a run is in progress | `gh run view --log` needs the whole run finished; only the group artifact helps | 5 |
| A local Stryker run hung on macOS | Mutation is only trustworthy on Linux in CI | 4 |

## 3. Never a silently broken main

| # | Improvement | Proof | Effort |
|---|---|---|---|
| S1 (not done: tried and turned off, every merge sent every open pull request back to a full run and saturated the free runners (quality.md); a red main opens an issue at once instead) | Require a branch up to date with `main` before merging (ruleset `strict_required_status_checks_policy`), with auto-merge updating the branch; the merge queue is not offered on a personal repository | Two pull requests that only break together cannot both merge | 0.5 d |
| S2 | A fast `build` gate in every pull request and on every push to `main`: compile the solution in Release and the desk with `tsc`, before any other group starts; a red build on `main` opens the watches issue at once | The run of 17 December would have failed in 3 min instead of in every group | 1 d |
| S3 (not done, same reason as S1) | Rebase or update open pull requests automatically when `main` moves (a small workflow calling `update-branch` on pull requests with auto-merge) | No pull request tested against an old `main` | 0.5 d |

## 4. Trustworthy and fast checks

| # | Today | Improvement | Proof | Effort |
|---|---|---|---|---|
| T1 (not done, 19 December 2026: a group restores in about 54 s and builds in 1 min 43 on its own engine, while waiting for a shared build takes 3 min 30 plus fetching its output; the groups now start with the build instead, which saves 3 min 30 per pull request; revisit if runner minutes become the limit) | The solution is compiled several times per run | Build once: one job publishes the compiled workspace as a Dagger cache export or an artifact, the test groups start from it (step 4 of the speed plan, never done) | Runner minutes per pull request, before and after | 3 d |
| T2 (done: tests named from the logs of failed attempts; failed .NET tests rerun once in the job to tell a flake from a regression, the group stays red, flaky ones named in the summary and collected by the watches; a weekly `stability` group runs the suites three times and names the tests whose outcome changes) | Flaky tests are noticed by hand | A test failing then passing on rerun is recorded (TRX of both attempts) and listed in the watches issue; three flakes of one test open an issue naming it | Pipeline health report of the watches | 1.5 d |
| T3 (started: floors raised to the scores of the full run of 19 December, then by tests that kill survivors to Gateway 74, Quoting.Grains 65, Pricing.Grains 56 (#461, #465, #470); grain survivors are partly a measure of the runner, see O4 of the architecture plan) | Mutation floors of 35 to 49 on the gateway and the grains; the full mutation takes up to 3 h 30 | Raise the floors from the kept reports; shard the full mutation by project over parallel jobs; publish the score badge from every full run | Floors at 80; weekly mutation under 60 min wall clock | with the tests |
| T4 (done: the simulated spot is a function of time, so two runs and two feeders read the same market (decision 0049, #464); a simulated venue catalog, its option quotes and calibration, an Aspire simulated mode; the `platform` group installs the platform on k3s with the simulated market and runs the `@smoke` end-to-end tests twice in Chromium) | End-to-end tests need the workstation platform and a live market | A replayed market source and an ephemeral environment in CI (Aspire in Dagger, or kind) for a smoke subset of the end-to-end tests on every pull request touching the desk or the gateway | The subset runs twice with identical results | 5 d |
| T5 (done: benchmarks using a changed project run in its pull request) | Performance budgets run weekly only | The allocation budget of the benchmarks a pull request touches runs in that pull request (planner by project) | A regression fails its own pull request | 1.5 d |
| T6 (done: delays injected, raised waits refused by `clockReads.test.ts`) | Coverage and desk timing differ under instrumentation | Tests never wait on real time for lazy modules: the test setup preloads them; a lint rule refuses a `findBy` timeout above the default | No test with a raised timeout | 0.5 d |

## 5. Readable failures

| # | Improvement | Proof | Effort |
|---|---|---|---|
| R1 (done: every group, the desk included, writes its verdict and summary in the job and comments the pull request, updated in place) | Each group writes its failing check, its last lines and a link to its report in the job summary and as a pull request comment updated in place | A failure is understood without opening a log | 1 d |
| R2 (done for failed .NET tests: TRX stack traces annotated on their line) | Compiler errors and test failures as GitHub annotations on the changed lines (problem matchers from the TRX and the build output) | Visible in the "Files changed" tab | 1 d |
| R3 (done: mutation score per context, desk included; each release keeps its own page under `/vX.Y.Z/`, listed newest first on the home page and attached to the release) | The living documentation covers the desk and shows mutation per context; one page per release kept under `/v0.3.0/` | A release links to the rules it proved | 1 d |

## 6. Delivery (the missing half of CI/CD)

| # | Today | Improvement | Proof | Effort |
|---|---|---|---|---|
| C1 (started: the release job opens the promotion of staging once its images are published and signed; Argo CD on a staging cluster waits for the Azure subscription) | A release publishes images and charts; nothing deploys them | Promotion by pull request: the release job opens a pull request that sets the platform version of `staging` in the Helmfile environment; Argo CD follows `main` | Merging the promotion deploys; reverting it rolls back | 2 d, after the Azure subscription |
| C2 (started: the readiness smoke test runs as an Argo CD PostSync hook after every sync, failing it; every workstation delivery ends by signing the trader in and watching an option chain stream on a fresh spot; the same watch inside staging and service objectives to come) | No verification after a deployment | Post-deployment checks as an Argo CD hook: smoke test, the watch of an option chain, service objectives over 15 min; failure marks the release unhealthy | A broken image never stays in staging | 2 d |
| C3 (started: canaries of the gateways and APIs aborted by a Prometheus analysis of server errors and p95 latency; the silo and feeders on rolling updates; the injected-error proof waits for a staging cluster) | Production would get every pod at once | Argo Rollouts canary for the gateways and the stateless APIs with analysis on error rate and latency; the silo and the feeders keep rolling updates with a disruption budget | A canary with injected errors is aborted | 3 d |
| C4 (done: `contractingMigrations` in the `contracts` group, against the model snapshots of the base branch) | Database migrations run before the rollout, expand/contract by convention only | A check that refuses a migration removing or renaming a column still read by the previous release (run the previous release's tests against the new schema) | A contracting migration fails its pull request | 2 d |
| C5 (first half done: delivery from its own checkout of a commit; reusing CI images dropped on 19 December 2026, since the workstation runs arm64 images CI does not build; earlier note: reusing CI images still to come) | The workstation delivery takes 20 to 40 min and reads the working tree | Deliver from a commit (a temporary worktree of the delivered commit), so the checkout stays free; reuse images published by CI for unchanged services instead of rebuilding | Delivery of a desk-only change under 10 min | 3 d |
| C6 (done: Kyverno enforces in staging and production the signature, SBOM and provenance of the release job of `ci.yml` on a version tag, never of a branch, a pull request or another workflow) | Images are signed, clusters do not verify | Kyverno `verifyImages` enforced in staging and production with the keyless identity of the release workflow | An unsigned image is refused | 1 d |

## 7. Supply chain and cost

| # | Improvement | Proof | Effort |
|---|---|---|---|
| K1 (configured: one group per ecosystem for minor and patch updates, merged by GitHub auto-merge once every required check is green, lock file maintenance too; majors keep their families and wait for a review; the Renovate GitHub App still has to be installed on the repository) | Dependency updates grouped and merged automatically when green (Renovate groups per ecosystem, lock files and checksums updated together) | One pull request a week instead of many | 1 d |
| K2 (done: minutes per group in the daily watches) | Runner minutes and duration per group reported weekly in the watches issue against the stage budget | A group above its budget is seen the same week | 0.5 d |
| K3 (done: `reproducibleServiceBuilds` in the weekly `stability` group compares two publications of every service; the daily chiseled base is left out) | A reproducibility check: build the service images twice and compare digests | Two builds of one commit give the same digests | 1.5 d |

## 8. Suggested order

1. **S1, S2, S3** (2 days): `main` cannot break silently again.
2. **R1, R2, T6, K2** (3 days): failures understood at a glance, budgets watched.
3. **T2, T5, T1** (6 days): flakes named, performance gated in pull requests, one build per run.
4. **C5** (3 days): a workstation delivery that no longer blocks the checkout.
5. **T3, T4** with the mutation work, then **R3**.
6. **C1 to C4, C6** when staging exists in Azure.
7. **K1, K3** at any time.
