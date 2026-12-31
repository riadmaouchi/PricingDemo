# Security

```mermaid
flowchart LR
    browser[Browser] -- "HTTPS, __Host- cookie, SameSite=Strict, X-CSRF" --> gw[Gateway BFF]
    gw -- OIDC code flow --> kc[Keycloak]
    gw -- "user access token (REST)" --> apis[APIs]
    silo[Silo] -- "client credentials (gRPC)" --> apis
    apis -- "JWT: issuer, audience, lifetime, scope per endpoint" --> apis
    subgraph Cluster
        gw
        apis
        silo
    end
```

## Identity and sessions

- Keycloak (OIDC) is the identity provider; realm `pricing`.
- The gateway and the APIs also read the tokens of Entra ID (never tried on a real tenant yet): scopes in `scp`, application roles in `roles` for a service, which count only when the token carries no scope, so the roles of a user never widen what the token allows. A renewed identity token gives roles only when its subject is the user of the session. The gateway and the APIs must share one application registration: Entra gives a user another `sub` in each application, and a client finds its own requests by it. The desk tools endpoint (`/mcp`) is not covered.
- Clients may sign in from a directory of their own (`Authentication:ClientDirectory`). The API picks the directory a token names, then checks it with the keys, issuer and audience of that directory only. Whatever that directory grants, its tokens keep only the scopes declared open to clients in the code (`ApiScope.IsOpenToClients`: listed options, pricing parameters, the client's own requests) and lose their application roles.
- The gateway is a Backend-for-Frontend: tokens never reach the browser. The session lives in a `__Host-` cookie with `SameSite=Strict`, encrypted by a Data Protection key ring shared in Valkey by every gateway pod.
- `/api`, `/bff/favourite-chains`, `/bff/web-vitals` and `/bff/logout` require the `X-CSRF: 1` header.
- Desk calls without a session answer 401 instead of redirecting to Keycloak; a session whose token Keycloak no longer renews is closed with a 401 instead of calling the APIs anonymously.
- Desk roles `client` and `trader` come from the `desk_roles` claim and are required per hub method. Roles and the `desk-roles` scope are reconciled into existing realms by the gateway image started with `--reconcile-desk-identity` (Argo CD job, Aspire resource, [decision 0080](decisions/0080-the-gateway-image-reconciles-the-desk-identity-in-keycloak.md)), idempotent.

## APIs

- JWT validation of issuer, audience and lifetime; the fallback policy denies anonymous access; scopes are endpoint policies documented in OpenAPI (`instruments.read`, `instruments.write`, `instruments.import`, `pricing-parameters.read`, `pricing-parameters.write`, `positions.read`).
- Rate limiting, security response headers, RFC 9457 problem details.
- The gateway limits HTTP requests and hub invocations per trader with token buckets (429 with `Retry-After`, `HubException` on hubs) and caps hub messages at 32 KB.
- Service to service: the silo uses client credentials (`pricing-engine`) for authenticated gRPC.

- The [client API](client-api.md) accepts only tokens issued for it (audience `pricing-client-api`) with the scope `quote-requests.trade` and the role `client`: a session of the site or a token of the desk opens nothing there, and its tokens open neither the hubs nor the desk. The client is the `sub` of the token; the request of another client and one that never existed get the same 404. Off by default.

## Kubernetes

- Pod Security `baseline` enforced cluster-wide and `restricted` audited for `pricing`; only namespaces whose agents need the host are `privileged` (`local-path-storage`, `monitoring`, `chaos-mesh`, `capd-system`).
- Containers run non-root on a read-only root filesystem with every capability dropped and the `RuntimeDefault` seccomp profile.
- Network policies deny by default; each allowed edge is explicit, including CloudNativePG poolers (selected by `cnpg.io/poolerName`).
- Database roles: migrations run with the owner role in one job per release; pods use a DML-only role.
- Kyverno requires signed images in staging and production, with their CycloneDX SBOM and an SLSA v1 provenance whose builder is the platform CI (`supplyChain.provenanceBuilderId`).
- Every published image carries an OpenVEX attestation stating each vulnerability Trivy finds in it: `affected` with the update to apply, `under_investigation` without an upstream fix, `not_affected` only from a justified assessment in `deploy/vex/assessments.json` ([decision 0017](decisions/0017-vex-states-never-suppresses.md)). The scan of `checks` never reads it: VEX informs consumers, it never silences a scanner.
- Secrets are generated inside the cluster by External Secrets Operator; the chart never renders a secret value ([configuration.md](configuration.md#secrets)).

## Encryption

TLS at the edge (Gateway API, cert-manager, HTTPS redirect, HSTS), strict mutual TLS between every pod with Istio ambient in staging and production, the callers from other namespaces (edge proxy, PostgreSQL operator, Prometheus, KEDA) included ([decision 0098](decisions/0098-callers-from-outside-the-platform-join-the-mesh.md)), PostgreSQL with `sslmode=require`.

## Images

.NET services on `aspnet:11.0-resolute-chiseled-composite` (distroless: no shell nor package manager, non-root, one image per architecture), the desk on `nginx-unprivileged` (Alpine, slim), every base image pinned by its digest, Keycloak as a pre-built optimised image (`kc.sh build`, `start --optimized`) on a read-only filesystem, a patched dependency checked with `sha256sum -c`. No HIGH or CRITICAL CVE at the Trivy scan.

## Desk headers

`web/nginx.conf` repeats in every location (nginx drops server-level `add_header` in a location that declares its own): Content Security Policy (`default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self' data:; connect-src 'self'; frame-src https://explore.<host>; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'`), `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer`, `Cross-Origin-Opener-Policy: same-origin`, `Cross-Origin-Resource-Policy: same-origin`, `Permissions-Policy`. Dagger `web-security-headers` runs the image and checks them; Playwright fails on any CSP violation.

The free exploration (Perspective, decision 0063) needs `blob:` scripts and WebAssembly, so it is served on `explore.<host>`, a host without gateway nor session cookie, under a policy of its own: `connect-src 'self'`, `form-action 'none'`, framed by its own desk only. The desk frames that one host and nothing else, and the client site frames nothing.

## Supply chain

| Area | Measure |
|---|---|
| NuGet | Audit of transitive packages fails the build, lock files with locked restore in CI, package source mapping, repository signature required (`nuget.config`) |
| npm | `npm ci --ignore-scripts --engine-strict`, `npm audit signatures`, zero moderate vulnerability in production dependencies, exact versions |
| Tools | Pinned with checksums in `mise.lock` and `dotnet-tools.json` |
| CI | OSV-Scanner, gitleaks, Semgrep, zizmor and actionlint for the GitHub workflows, Trivy for images and rendered manifests, CycloneDX SBOM (Syft), cosign keyless signature, SBOM attestation and SLSA v1 provenance attestation (builder, parameters, source digest, base image and its digest, CI run), Renovate (minor and patch updates grouped per ecosystem and merged once green, majors opened only once ticked in its dashboard then reviewed, the images of the pipeline included, `renovate.json`) |
| Every pull request, on trial since 31 December 2026 | CodeRabbit reads the change with the rules of the project (`.coderabbit.yaml`), dependency updates, drafts and the release request included, and comments what could give a wrong price, a wrong risk, a lost trade or a leak. It approves a change it has nothing to say against and asks for changes otherwise; its approval is not required to merge. It commits nothing and leaves the description alone, which release-please reads; a remark left without an answer holds the merge, since `main` asks for every discussion to be resolved. The free plan for public repositories |
| Every Sunday | CodeQL follows data through the C#, TypeScript and Rust code and the workflows, where Semgrep reads patterns; OpenSSF Scorecard reads the practices of the repository (branch protection, pinned actions, permissions of tokens). Their findings go to code scanning and block no change; the score of Scorecard is published by the OpenSSF ([the page of the repository](https://scorecard.dev/viewer/?uri=github.com/riadmaouchi/PricingDemo)), which the badge of the README reads; both live in GitHub (`security-review.yml`), not in Dagger, since they read what only GitHub holds |
