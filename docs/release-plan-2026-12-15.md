# Semantic versioning and releases — plan of 15 December 2026

Status: steps 1 to 7 delivered on 15 December 2026 (#98, #102 to #107); decision 0025. The first release waits for the release pull request.

The platform has never been released: no tag, no GitHub release. The `release` job of `ci.yml` exists (triggered by a `v*` tag, it signs and publishes images and charts with SBOM, SLSA provenance and VEX), but it targets a Harbor registry whose variables and secret are not configured on the public repository, so it would fail. Versions are written by hand and never move: `0.1.0` in both charts and in the desk, the SDK default `1.0.0` in every assembly and image label.

## 1. Target

- **One version for the platform**, `MAJOR.MINOR.PATCH` (SemVer 2.0.0), shared by the services, the desk, the images and the charts: they are built, tested and delivered together, and the published contracts are tested together.
- **Every merge on `main` says what it changes for a consumer**; the next version follows from the merged pull requests, never from a guess at release time.
- **A release is one decision**: a release pull request, kept up to date by the CI, shows the next version and its notes; merging it tags, builds, signs and publishes.
- **Every build carries its version**: a release carries `X.Y.Z`, any other build `X.Y.Z-dev+sha` (the current version, a development suffix and the commit when the build sees the repository), in the assemblies, the image labels, the OpenTelemetry `service.version`, the health endpoint and the desk.

## 2. What a version number means here

| Bump | When a merged change… |
|---|---|
| MAJOR | breaks a published contract: REST (OpenAPI, already checked by `oasdiff`), gRPC (`buf breaking`), integration events (wire compatibility tests), desk hubs and wire types, Helm values that existing environments set, or a database change that is not expand/contract |
| MINOR | adds something a consumer can use: endpoint, event, hub method, chart value, desk feature, desk measure |
| PATCH | fixes behaviour without changing a contract |
| none | changes no shipped artifact: documentation, tests only, CI, workstation tooling |

Before `1.0.0` (SemVer item 4), a breaking change bumps MINOR; `1.0.0` is a decision taken with the first environment that consumers rely on (`staging`, issue #26).

The contract checks already exist; they guard the title: a change whose OpenAPI or proto check reports a breaking change passes only when its title declares it with `!` (the `contracts` job reads the title again at each run, so editing the title and rerunning the job is enough).

## 3. How the bump is declared: Conventional Commits (decided)

The title of each pull request, which becomes the squash commit on `main`, follows Conventional Commits 1.0.0: `type(scope): description`, where the description keeps the business prose of the repository.

| Type | Bump | Examples of this repository |
|---|---|---|
| `feat` | MINOR | a desk view, an endpoint, an event, a chart value |
| `fix` | PATCH | a pricing defect, a quoting race |
| `perf` | PATCH | an allocation budget gained |
| `feat!`, `fix!` or a `BREAKING CHANGE:` footer | MAJOR (MINOR before 1.0.0) | a removed endpoint, a renamed event field |
| `build`, `ci`, `test`, `docs`, `refactor`, `style`, `chore` | none | dependency of the tooling, pipeline, tests, documentation |
| `deps` | PATCH | a shipped dependency upgraded (NuGet, npm, base image) |

Scopes are the bounded contexts and the shipped parts: `pricing`, `quoting`, `positions`, `instruments`, `market-data`, `parameters`, `request-history`, `gateway`, `desk`, `messaging`, `deploy`, `ci`.

The plan job refuses a pull request whose title does not parse (pure logic in `ci/plan`, tested), and a pull request whose OpenAPI or proto check reports a breaking change must declare it with `!` in its title. Dependabot titles are configured with the `deps` prefix.

## 4. How a release happens: release-please (decided: release on the merge of the release pull request)

1. On every push to `main`, release-please (`googleapis/release-please-action`, pinned by commit) reads the Conventional Commits since the last `v*` tag and opens or updates one pull request, `chore(main): release X.Y.Z`, that changes only version files: `Directory.Build.props` (`VersionPrefix`), both `Chart.yaml` (`version`, `appVersion`), `web/package.json`, `.release-please-manifest.json` and `CHANGELOG.md` (sections by type).
2. Merging it (squash, through the ruleset like any change) is the release decision: release-please tags `vX.Y.Z` and creates the GitHub release with the changelog section.
3. The tag starts the existing `release` job, which builds, signs and attests images and charts and attaches the SBOMs, the provenance and the checksums to that release, then marks it immutable.

The release pull request needs its checks like any other; a token from a GitHub App (or `GITHUB_TOKEN` with "Allow GitHub Actions to create pull requests") lets its push start them.

## 5. Where releases are published: GHCR (decided)

Images `ghcr.io/riadmaouchi/pricing-<service>:X.Y.Z` and charts `oci://ghcr.io/riadmaouchi/pricing-charts`, authenticated by `GITHUB_TOKEN` (`packages: write`), signed keyless with the workflow identity (already in place), public like the repository. Harbor is no longer the default target of the workflow; `release` keeps the registry as a parameter.

## 6. Work, in order

| # | Pull request | Proof |
|---|---|---|
| 1 | Conventional Commits title check in the plan job (types, scopes, `!`), template and contributing note, Dependabot prefix | `ciModuleTests`; a pull request with a prose title fails the plan |
| 2 | Version of every build: `VersionPrefix` `0.1.0` in `Directory.Build.props`, suffix `dev` unless `PlatformRelease` (set by the `release` function), commit appended by the SDK; assemblies, image labels, `service.version`, liveness answer, desk status bar (`DESK_RELEASE`) | A build shows its version on `/alive` and in the desk; tests of the version computation |
| 3 | Breaking contract checks require a breaking title instead of failing | A breaking OpenAPI change with `feat(x)!:` passes, without `!` fails |
| 4 | release-please: configuration, manifest at `0.1.0`, extra files (props, charts, package.json), workflow on `main` | The release pull request appears after the next `feat` or `fix` merge |
| 5 | `release` job to GHCR: tag from release-please, images and charts signed, SBOMs, provenance and checksums attached, immutable release, tag ruleset (only the workflow creates `v*`) | First release `v0.1.0` (or the first computed one) verified with `cosign verify` and `gh attestation verify` |
| 6 | Deploy a release by version: Helmfile `staging` and `production` take a platform version, Argo CD follows it; the workstation keeps content tags | `platform:verify` renders a version; rollback is the previous version |
| 7 | Decision record 0025 and documentation (`quality.md`, `operations.md`, `CLAUDE.md` commit convention) | — |

## 7. Decisions (15 December 2026)

1. Conventional Commits titles, with release-please.
2. GitHub Container Registry.
3. First version `v0.1.0`; `1.0.0` with the first environment consumers rely on.
4. A release is published when the maintainer merges the release pull request.
