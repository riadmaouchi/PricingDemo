# 0005 — Rate limits held per pod

**Context.** Nothing bounded the requests of a client on the gateway (APIs, SignalR hubs, favourites).

**Decision.** A token bucket per trader (or per address without a session) on HTTP requests and on hub invocations, held in each gateway pod (`DeskRequestLimits`). Answer 429 with `Retry-After`, `HubException` on hubs.

**Consequences.** With N pods, a trader can get up to N times the limit depending on load balancing. An exact limit would need a shared counter in Valkey on every request; judged disproportionate while the limit is a safeguard and not a contractual quota.
