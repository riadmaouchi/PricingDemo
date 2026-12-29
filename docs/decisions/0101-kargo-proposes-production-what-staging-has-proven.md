# 0101 — Kargo proposes to production what staging has proven

**Status.** Accepted on 29 December 2026. Continues [decision 0025](0025-semantic-versions-released-by-release-please.md).

**Context.** A release reaches staging by a pull request that its `release` job opens once the images are signed. Production was a pull request written by hand "once the version has run on staging". Nothing checked that it had, nor for how long.

**Decision.**

- **Kargo opens the production pull request.** It follows `deploy/environments/staging.yaml` on `main`. A version counts as delivered once Argo CD has synchronised staging and finds it healthy, smoke tests included; it is offered to production after 24 hours on staging without being replaced.
- **It proposes, the maintainer decides.** The only thing Kargo changes is `imageTag` in `production.yaml`, on a branch of its own, in a pull request with the ordinary checks. Merging it accepts the version, closing it refuses it.
- **The staging pull request stays with the `release` job**, the one place that knows every image is published and signed. Kargo watching the registry could see one image before the others.
- **No interface, no account.** Its API is off: everything it does shows in Git and in its own resources. It has no administrator password to keep.
- It lives in the staging cluster (`components.kargo`), and its stages are a small chart, `release-promotion`.

**Consequences.**

- Off in every environment until staging runs. It has never run on a cluster: the files were checked against the schemas published by Kargo, and staging was rendered with it.
- It needs a token that may push a branch and open a pull request, in a secret somebody creates ([running](../running.md#propose-production-with-kargo)).
- A version replaced on staging before 24 hours is never offered. An urgent fix still goes to production by a pull request written by hand.
- Any change of `staging.yaml` starts a new period, a setting as much as a version, since what ran before is no longer what runs.
- Production counts as promoted when the pull request is merged. Kargo does not look at the production cluster.
