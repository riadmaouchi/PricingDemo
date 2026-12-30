# 0023 — CI runs one job per check group, only for what a change can break

**Context.** The repository is private on the GitHub free plan: 2,000 runner minutes a month. `checks` ran every check in one Dagger engine on one runner: about 15 GB of free disk (the first full run failed with ENOSPC), and one failing check (the known Keycloak CVE) cancelled every other one, so a run told nothing about the rest. Running everything on every push would spend the monthly minutes in about ten pushes.

**Decision.**
- `checkGroup` splits the checks into seven groups: `dotnet` (build, unit, grain and concurrency tests, migrations), `mutation`, `desk`, `integration` (against a Docker engine running inside Dagger), `images` (image scan, Kubernetes configuration scan, Helm lint and unit tests, deployment checks), `static` (format, InspectCode, contracts, secrets, Semgrep, dependency audit, tool tests) and `benchmarks` (allocation budget). `checks` runs every group, for the workstation.
- Mutation follows the diff: .NET mutates only the changed source files of the changed projects (`--mutate`), a whole project when only its tests change; the desk keeps its Stryker incremental baseline in the GitHub Actions cache (per branch, falling back on `main`). InspectCode runs only when C# or its rules change. Benchmarks run weekly, manually, on tags, or when a benchmark or its budget changes.
- The workflow plans first (`ci/plan/ciPlan.ts`, tested by `ciModuleTests`): a pull request or a push on `main` runs only the groups its changed files can break, and mutation only for the changed projects and test projects (every project when shared build inputs change). A change to `ci/` or `.github/` runs every group but the benchmarks; a tag, the weekly schedule (Monday 03:00 UTC) and a manual dispatch run everything.
- Each group runs on its own runner (`fail-fast: false`), after removing the preinstalled toolchains the checks never use (about 30 GB). The `checks` job aggregates the matrix into one stable status, the one `main` protection requires.

**Consequences.** A documentation change costs one short job; a desk change does not build .NET. Each group reports its own verdict, so a red image scan no longer hides the tests. Every runner starts cold (no shared Dagger cache): each group restores its own packages. The full suite still runs at no cost on the workstation (`dagger call checks`).

## Revision — 7 December 2026

A pull request runs what its change can break, nothing else:

| Change | Groups |
|---|---|
| C# source | `quality`, `contracts`, `static`, mutation of the changed files |
| Unit tests | `quality`, `contracts`, `static`, mutation of that test project |
| Integration or contract tests | `quality`, `contracts`, `static` |
| Desk | `desk` (incremental mutation), `static` |
| Image recipes (Dockerfile, project files, lock files, nginx), chart, `eng/` | `images` |
| Documentation | `static` |
| Pipeline (`ci/`, `.github/`) | every group, mutation of one canary project |

`contracts` holds the .NET checks that do not run tests (format, InspectCode, OpenAPI and protobuf lint and breaking changes); `static` holds the checks that do not depend on a language (secrets, Semgrep, tool tests, dependency audit when dependencies change). After a merge, `main` builds every image (catching a Native AOT publish failure before delivery) and does not mutate again; the release job no longer reruns the checks; the weekly run runs everything.

**Update (14 December 2026).** The `dotnet` and `integration` groups are folded into `quality`, which already built the solution and ran the unit, grain, integration and contract tests with coverage: it also checks that the migrations match the model, on the same build, and without the Sonar token (pull requests from forks) it runs the same tests without the analysis. One fewer build and one fewer Docker engine per pull request, and the integration and contract tests no longer pull their images twice.

**Update (30 December 2026).** The format of the C# files is checked in `static`, no longer in `contracts`: it took up to 2 min 15 beside the compilation that InspectCode and the OpenAPI checks wait for, on the same four cores, and `contracts` was above its budget of 7 minutes (median 8.1) while `static` ends in about 2 min 20 for a budget of 4. What is checked does not change; a change of the benchmarks now runs `static`, and a change of `.editorconfig` alone, which ran no format check on its pull request, does.
