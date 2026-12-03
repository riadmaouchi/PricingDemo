# 0023 — CI runs one job per check group, only for what a change can break

**Context.** The repository is private on the GitHub free plan: 2,000 runner minutes a month. `checks` ran every check in one Dagger engine on one runner: about 15 GB of free disk (the first full run failed with ENOSPC), and one failing check (the known Keycloak CVE) cancelled every other one, so a run told nothing about the rest. Running everything on every push would spend the monthly minutes in about ten pushes.

**Decision.**
- `checkGroup` splits the checks into six groups: `dotnet` (build, unit, grain and concurrency tests, migrations, allocation budget), `mutation`, `desk`, `integration`, `images` (image scan, Kubernetes configuration scan, Helm lint and unit tests, deployment checks) and `static` (format, InspectCode, contracts, secrets, Semgrep, dependency audit, tool tests). `checks` runs the six groups, for the workstation.
- The workflow plans first (`eng/ci_plan.py`, tested): a pull request or a push on `main` runs only the groups its changed files can break, and mutation only for the changed projects and test projects (every project when shared build inputs change). A change to `ci/` or `.github/`, a tag, the weekly schedule (Monday 03:00 UTC) and a manual dispatch run everything.
- Each group runs on its own runner (`fail-fast: false`), after removing the preinstalled toolchains the checks never use (about 30 GB). The `checks` job aggregates the matrix into one stable status, the one `main` protection requires.

**Consequences.** A documentation change costs one short job; a desk change does not build .NET. Each group reports its own verdict, so a red image scan no longer hides the tests. Every runner starts cold (no shared Dagger cache): each group restores its own packages. The full suite still runs at no cost on the workstation (`dagger call checks`).
