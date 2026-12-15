# Semantic versioning and releases — plan of 15 December 2026

The platform has never been released: no tag, no GitHub release. The `release` job of `ci.yml` exists (triggered by a `v*` tag, it signs and publishes images and charts with SBOM, SLSA provenance and VEX), but it targets a Harbor registry whose variables and secret are not configured on the public repository, so it would fail. Versions are written by hand and never move: `0.1.0` in both charts and in the desk, the SDK default `1.0.0` in every assembly and image label.

## 1. Target

- **One version for the platform**, `MAJOR.MINOR.PATCH` (SemVer 2.0.0), shared by the services, the desk, the images and the charts: they are built, tested and delivered together, and the published contracts are tested together.
- **Every merge on `main` says what it changes for a consumer**; the next version follows from the merged pull requests, never from a guess at release time.
- **A release is one decision**: a release pull request, kept up to date by the CI, shows the next version and its notes; merging it tags, builds, signs and publishes.
- **Every build carries its version**: a release carries `X.Y.Z`, any other build `X.Y.Z-dev.N+sha` (the next version, the commits since the last tag and the commit), in the assemblies, the image labels, the OpenTelemetry `service.version`, the health endpoint and the desk.

## 2. What a version number means here

| Bump | When a merged change… |
|---|---|
| MAJOR | breaks a published contract: REST (OpenAPI, already checked by `oasdiff`), gRPC (`buf breaking`), integration events (wire compatibility tests), desk hubs and wire types, Helm values that existing environments set, or a database change that is not expand/contract |
| MINOR | adds something a consumer can use: endpoint, event, hub method, chart value, desk feature, desk measure |
| PATCH | fixes behaviour without changing a contract |
| none | changes no shipped artifact: documentation, tests only, CI, workstation tooling |

Before `1.0.0` (SemVer item 4), a breaking change bumps MINOR; `1.0.0` is a decision taken with the first environment that consumers rely on (`staging`, issue #26).

The contract checks already exist; they become the guard of the label: a pull request whose OpenAPI or proto check reports a breaking change must carry `semver:major` (today such a change simply fails).

## 3. How the bump is declared: labels

| Option | For | Against |
|---|---|---|
| **Labels** `semver:major`, `semver:minor`, `semver:patch`, `semver:none` (recommended) | Titles stay in the business prose of the repository; notes are grouped by label; one required check | One label to set per pull request |
| Conventional Commits titles (`feat:`, `fix:`, `feat!:`) with release-please or semantic-release | Standard tools, no custom code | Changes the title style of every pull request; squash titles become prefixes |

With labels: the plan job refuses a pull request without exactly one `semver:*` label (pure logic in `ci/plan`, tested), and the pull request template says which one to choose. Dependabot and dependency upgrade pull requests default to `semver:patch`.

## 4. How a release happens: a release pull request

1. On every push to `main`, a Dagger function reads the pull requests merged since the last `v*` tag (GitHub API), computes the next version (highest label wins) and writes the notes grouped by label (`.github/release.yml` categories).
2. It opens or updates one pull request, `Release X.Y.Z`, that only changes version files: `Directory.Build.props` (`VersionPrefix`), both `Chart.yaml` (`version`, `appVersion`), `web/package.json`, and `CHANGELOG.md`.
3. Merging it (squash, through the ruleset like any change) is the release decision. The push of that merge tags `vX.Y.Z` from the CI, which starts the existing `release` job.
4. The `release` job builds, signs and attests images and charts, then creates the GitHub release with the notes, the SBOMs, the provenance and the checksums attached, marked immutable.

Rejected alternatives: a draft GitHub release published by hand (the version files are never updated in the repository), automatic release on every merge (a release per dependency upgrade, no decision point).

## 5. Where releases are published

| Option | For | Against |
|---|---|---|
| **GitHub Container Registry** `ghcr.io/riadmaouchi/pricing-*` and OCI charts (recommended) | Free for a public repository, authenticated by `GITHUB_TOKEN` (`packages: write`), no secret to keep, cosign keyless already works with the workflow identity | One more registry next to the workstation one |
| Harbor (current code) | Already written | Needs a registry, a robot account and a secret; nothing configured |

The registry becomes a parameter of `release` (it already is); the workflow passes `ghcr.io/${{ github.repository_owner }}`.

## 6. Work, in order

| # | Pull request | Proof |
|---|---|---|
| 1 | Labels `semver:*` and the required label check in the plan job; template; Dependabot default | `ciModuleTests`; a pull request without label fails the plan |
| 2 | Version of every build: `VersionPrefix` in `Directory.Build.props`, `X.Y.Z-dev.N+sha` computed by the plan job and passed to builds; assemblies, image labels, `service.version`, health endpoint, desk footer | A build shows its version on `/alive` and in the desk; tests of the version computation |
| 3 | Breaking contract checks require `semver:major` instead of failing | A pull request with a breaking OpenAPI change and the label passes, without it fails |
| 4 | Release pull request maintained on each push to `main`: next version, notes, version files, `CHANGELOG.md` | Tests of the next version and of the notes; the release pull request appears after a merge |
| 5 | Tag on merge of the release pull request; `release` job to GHCR with immutable GitHub release and attached SBOMs, provenance, checksums; tag ruleset (only the workflow creates `v*`) | First release `v0.1.0` published and verified with `cosign verify` and `gh attestation verify` |
| 6 | Deploy a release by version: Helmfile environments `staging` and `production` take a platform version, Argo CD follows it; the workstation keeps content tags | `platform:verify` renders a version; rollback is the previous version |
| 7 | Decision record (0025) and documentation (`quality.md`, `operations.md`) | — |

## 7. Decisions to take

1. Labels (recommended) or Conventional Commits titles.
2. GHCR (recommended) or Harbor.
3. First version: `v0.1.0` (recommended, the platform is not yet consumed) or `v1.0.0`.
4. Release cadence: when the maintainer merges the release pull request (recommended), or a weekly automatic release when the release pull request is not empty.
