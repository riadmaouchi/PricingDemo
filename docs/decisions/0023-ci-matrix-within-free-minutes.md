# 0023 — CI runs one job per check group, only for what a change can break

**Context.** The repository is private on the GitHub free plan: 2,000 runner minutes a month. `checks` ran every check in one Dagger engine on one runner: about 15 GB of free disk (the first full run failed with ENOSPC), and one failing check (the known Keycloak CVE) cancelled every other one, so a run told nothing about the rest. Running everything on every push would spend the monthly minutes in about ten pushes.

**Decision.**
- `checkGroup` splits the checks into seven groups: `dotnet` (build, unit, grain and concurrency tests, migrations), `mutation`, `desk`, `integration` (against a Docker engine running inside Dagger), `images` (image scan, Kubernetes configuration scan, Helm lint and unit tests, deployment checks), `static` (format, InspectCode, contracts, secrets, Semgrep, dependency audit, tool tests) and `benchmarks` (allocation budget). `checks` runs every group, for the workstation.
- Mutation follows the diff: .NET mutates only the changed source files of the changed projects (`--mutate`), a whole project when only its tests change; the desk keeps its Stryker incremental baseline in the GitHub Actions cache (per branch, falling back on `main`). InspectCode runs only when C# or its rules change. Benchmarks run weekly, manually, on tags, or when a benchmark or its budget changes.
- The workflow plans first (`eng/ci_plan.py`, tested): a pull request or a push on `main` runs only the groups its changed files can break, and mutation only for the changed projects and test projects (every project when shared build inputs change). A change to `ci/` or `.github/` runs every group but the benchmarks; a tag, the weekly schedule (Monday 03:00 UTC) and a manual dispatch run everything.
- Each group runs on its own runner (`fail-fast: false`), after removing the preinstalled toolchains the checks never use (about 30 GB). The `checks` job aggregates the matrix into one stable status, the one `main` protection requires.

**Consequences.** A documentation change costs one short job; a desk change does not build .NET. Each group reports its own verdict, so a red image scan no longer hides the tests. Every runner starts cold (no shared Dagger cache): each group restores its own packages. The full suite still runs at no cost on the workstation (`dagger call checks`).

## Revision — 7 December 2026

A pull request runs what its change can break, nothing else:

| Change | Groups |
|---|---|
| C# source | `dotnet`, `integration`, `contracts`, `static`, mutation of the changed files |
| Unit tests | `dotnet`, `contracts`, `static`, mutation of that test project |
| Integration or contract tests | `integration`, `contracts`, `static` |
| Desk | `desk` (incremental mutation), `static` |
| Image recipes (Dockerfile, project files, lock files, nginx), chart, `eng/` | `images` |
| Documentation | `static` |
| Pipeline (`ci/`, `.github/`) | every group, mutation of one canary project |

`contracts` holds the .NET checks that do not run tests (format, InspectCode, OpenAPI and protobuf lint and breaking changes); `static` holds the checks that do not depend on a language (secrets, Semgrep, tool tests, dependency audit when dependencies change). After a merge, `main` builds every image (catching a Native AOT publish failure before delivery) and does not mutate again; the release job no longer reruns the checks; the weekly run runs everything.

## Revision — 8 December 2026: the workstation runner

The 2,000 free minutes of the month ran out on 8 December (about 2,050 minutes used, most of them by full runs while the pipeline was rebuilt). Every job now runs where the repository variable `CI_RUNS_ON` says: `["self-hosted","pricing-workstation"]` sends them to a runner on the Mac (`mise run ci:runner install|start|stop|status|remove`, pinned version checked by digest), an empty variable sends them back to GitHub. On the Mac, steps that only serve GitHub machines (freeing the disk, the engine image from the Actions cache) are skipped: the Dagger engine and its cache already live in the Podman machine, so a group reuses the build of the previous one. Jobs wait while the Mac sleeps; the runner is for a private repository only.
