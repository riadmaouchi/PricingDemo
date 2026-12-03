# 0002 — Positions in a dedicated service

**Context.** Trades executed on requests for stream had to produce desk positions. Two options: an Orleans grain in the silo, or a bounded context with its own database.

**Decision.** A `Positions` context (Entities, UseCases, Adapters, Api) with its PostgreSQL database and `positions` schema, fed by `TradeExecuted` (durable, competing consumers, idempotent by trade id).

**Consequences.** Positions survive any restart of the engine and are read over REST. The cost: one more database, pooler, API and their network policies; the workstation memory budget accounts for them.
