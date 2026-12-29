# 0043 — Main runs the tests after a merge, the night runs the rest

**Context.** Measured over 186 runs from 19 to 20 December 2026 (6,068 runner minutes): pull requests used 55 % of the minutes, pushes to `main` 30 % and the release pull request 15 %. Every merge re-ran on `main` the groups its pull request had just passed, plus a mutation of the whole desk (28 minutes median, 800 minutes in two days) to keep the incremental baseline; every merge also updated the release pull request, which release-please dispatched to a full run (36 in two days) although it changes only the changelog and the versions. With 20 concurrent jobs, pull requests waited 15 to 20 minutes for a runner at the 90th percentile, and a pull request took 23 minutes median, 38 at the 90th percentile, from push to verdict. The maintainer chose to lighten both (20 December 2026).

**Decision.**
- After a merge, `main` runs the `build` job, `quality` (every test project, and the Sonar analysis of `main`) and `images` when code changed (`afterMerge`, `groupsAfterMerge`). Two pull requests green alone that break together are still caught at once: by `build` for compilation, by `quality` for tests.
- Every night but Monday (`0 2 * * 0,2-6`) a `nightly` run checks `main` with every group of a pipeline change (`nightlyGroups`), the .NET mutation only for the projects changed since the last night, mutated whole (25 December 2026, once pull requests mutated changed lines only): `platform`, `contracts`, `static`, `deployment`, `concurrency`, and the whole desk mutated incrementally on four runners, whose merged results are the baseline every pull request restores. Monday keeps the weekly run of everything (3,000 Coyote interleavings, mutation of every project, benchmarks, time travel, stability). A red nightly opens the "main is red" issue like a red push.
- The release pull request (branch `release-please--…`) runs `static` and `deployment` only (`releasePullRequest`); the tag it creates still runs everything before anything is published.

**Consequences.**
- A regression only `platform`, `contracts` or the desk mutation would see, made by two pull requests together, is found the next night instead of within the hour.
- The desk mutation baseline is at most a day old; a pull request re-mutates its own files anyway.
- Runner minutes on `main` and the release pull request fall by about 35 % of the total, which leaves the 20 concurrent jobs to pull requests.
