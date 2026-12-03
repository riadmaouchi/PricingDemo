# 0007 — Dagger integration tests on the workstation

**Context.** In Dagger, the relayed Podman socket never returns the answer of `docker start` nor `exec`: Testcontainers tests hung. On Linux CI the local Docker socket works.

**Decision.** Readiness of PostgreSQL and Valkey is awaited from the test process (`tests/ContainerReadiness`), never through `exec`. On the workstation, `mise run ci:integration` opens the Podman API over TCP on the bridge address (10.88.0.1:2375) for the duration of the run, then closes it.

**Consequences.** During the run, any container of the VM can drive Podman as root; an exposure accepted for a few minutes on a development workstation, never elsewhere.
