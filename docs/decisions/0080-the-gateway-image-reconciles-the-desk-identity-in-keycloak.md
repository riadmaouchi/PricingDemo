# 0080 — The gateway image reconciles the desk identity in Keycloak

**Context.** Keycloak imports its realm once, when it does not exist. Roles, scopes and clients added later were reconciled by a shell script built into the Keycloak image. Each of its calls to `kcadm` started a Java process. On the four platform installs read on 28 December 2026, this job was the last thing the install waited for, up to 2 min 30 after the services were ready. The script had no test of its own, and the names it repeated (scopes, audiences, the claim of the desk roles) could drift from those the gateway checks.

**Decision.** The gateway image runs the reconciliation when it is started with `--reconcile-desk-identity`, as the services migrate their database with `--migrate-database`. One program signs the administrator in and calls the administration API of Keycloak over one connection.

- **Same job, same settings.** The Kubernetes job keeps its name, its network policy and its environment variables. Its name now follows the gateway image, so it runs when that image or the realm settings change.
- **One source for the names.** The scope and audience of the model context and of the client API, the desk roles and their claim are the constants the gateway validates tokens with.
- **It waits for the realm, not only for Keycloak.** Keycloak answers before its first import is over.
- **It stays idempotent.** What exists is kept; only secrets, addresses of the client site and scope assignments are written again.

**Consequences.** The gateway image holds code that only an administrator can use: it does nothing without the administrator password, which only the job receives. Aspire runs the same program from the source instead of a second Keycloak container. The tests run against an in-memory Keycloak; the `platform` group proves it on a real one at each change of the gateway or the chart.
