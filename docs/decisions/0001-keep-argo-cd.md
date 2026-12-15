# 0001 — Keep Argo CD

**Context.** Workstation deliveries took 15 to 20 minutes. The question: is Argo CD too complex, would an alternative (Flux, a direct `helm upgrade`) fit better?

**Decision.** Keep Argo CD, but deliver it pre-rendered manifests (`eng/renderDeploymentCommand.ts`, one application per Helmfile release, an OCI artifact) and content-tagged images (`c-<digest>`): only images whose content changed are built, only the services concerned restart.

**Consequences.** A delivery without change takes about one minute, a desk delivery two to three. The same manifests serve the workstation and, later, staging and production. Helm hooks become jobs named after a digest of their inputs (Argo CD reruns hooks on every sync).
