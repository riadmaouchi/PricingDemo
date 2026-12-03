# 0004 — Request for stream state in Valkey

**Context.** Requests for stream, their decisions and the blotter lived in grain memory: a silo restart lost the audit trail, and a trade executed but not yet published could be lost.

**Decision.** Orleans grain storage `quoting` on the cluster Valkey (AOF every second, persistent volume). Each request writes a JSON snapshot of its entity at every decision and every new quote version; the legs of a trade are written before they are published (outbox). The desk grain persists its halt and the requests it follows.

**Alternatives rejected.** An event journal in PostgreSQL: richer for audit, but one more database and schema for Quoting and a higher write cost on the hot path.

**Consequences.** A restored request says so in its history; an interrupted publication resumes without duplicates. Keys are never purged: archiving to an audit store remains to do. Valkey is not replicated: losing it loses the history (but not positions, published to the durable broker).
