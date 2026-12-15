<!-- Title: Conventional Commits, `type(scope): description` in lower case without a full stop. feat → minor, fix/perf/deps → patch, `!` → breaking; build/ci/test/docs/refactor/style/chore → no release. Scopes: pricing, quoting, positions, instruments, market-data, parameters, request-history, gateway, desk, messaging, platform, images, deploy, workstation, ci. -->

## What and why

## Checked

- [ ] `mise run ci:group <group>` passed for the groups this change touches
- [ ] Performance claim: benchmark and before/after numbers in `docs/benchmarks.md`
- [ ] Changed projects: Stryker score not lower
- [ ] Shared mutable state outside a grain: Coyote scenario
- [ ] Chart change: helm-unittest case
- [ ] Structuring choice: decision record in `docs/decisions/`
- [ ] Failure understood: line in `docs/pitfalls.md`

Tick what applies; delete what does not.
