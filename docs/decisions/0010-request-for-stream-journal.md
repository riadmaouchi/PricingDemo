# 0010 — Requests for stream journaled with Orleans Journaling

**Context.** Decision 0004 stored each request for stream as one JSON snapshot in grain storage, rewritten with every decision at each new quote version; it rejected an event journal in PostgreSQL as too costly on the hot path. Orleans 10 ships `Microsoft.Orleans.Journaling` (alpha) with a Redis provider.

**Decision.** `QuoteStreamGrain` is a `DurableGrain` with four journaled states on the cluster Valkey: the request without its decisions (`IDurableValue`), its decisions (`IDurableList`, appended, the oldest after the request dropped beyond 100 like the entity does), the legs still to publish and the settlement time. Entries are JSON Lines (`UseJsonJournalFormat` with the request serializer options) so that domain types carry no Orleans attribute. Tests share one volatile journal provider between the two silos.

**Consequences.** A write is 752 bytes whatever the history, instead of 1.9 to 13.5 KB ([benchmarks](../benchmarks.md#request-for-stream-persistence-quotingpersistencebenchmarks-2026-11-29)). The API is experimental (`ORLEANSEXP005` accepted in the projects that use it) and alpha: a package update may change it. Requests persisted by the previous grain storage are not migrated: an open request lives two minutes and a settled one five.
