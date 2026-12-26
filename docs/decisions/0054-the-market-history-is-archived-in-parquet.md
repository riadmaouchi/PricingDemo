# 0054 — The market history is archived and replayed in Parquet

**Status.** Accepted by the maintainer on 23 December 2026.

**Context.** Decision 0053 keeps the market in TimescaleDB: 30 days on the workstation, 400 elsewhere, then the retention policy drops it. Three needs reach beyond that store: a history older than its retention for execution analysis, a recorded day kept as a fixture so the replay engine (B1) and the backtests (B2, B3) run in Dagger without a database, and analysis outside the platform without querying production. A relational store suits none of them: they read whole days, column by column, once written.

**Decision.**
- **TimescaleDB stays the live store.** The recorder keeps writing small batches with duplicates ignored; Parquet suits none of that (no index, no upsert, files written whole).
- **Each day is exported in Parquet**, one file per underlying and kind (spot ticks, option samples), partitioned by day (`kind=…/underlying=…/day=YYYY-MM-DD/part.parquet`), written to object storage before the retention drops the day. The export is a job of the market history context, idempotent by day and file (a day already exported is not written again, a day rewritten replaces its file), which any replica may run (decision on active-active).
- **Written with a library, not by hand**: DuckDB.NET (`COPY (SELECT …) TO … (FORMAT parquet)` straight from PostgreSQL) or Parquet.Net, chosen when the export is built, with a test that reads the file back.
- **Readings go through the same port.** The history readings (`IMarketHistory`) read TimescaleDB for recent periods and the Parquet files for archived days; callers do not know which.
- **A recorded day is a Parquet fixture.** The replay engine and the backtests load a day from Parquet files checked into the fixtures of their tests, so a replay runs the same twice and in Dagger without a database.
- **Analysis reads the files**: DuckDB or Polars query the archive directly; nothing outside the platform queries the production database.
- Timescale's tiering to S3 in Parquet is in their cloud offer only, not in the open source extension; if the volume ever moves to ClickHouse (decision 0053), ClickHouse reads and writes Parquet natively, so the archive stays readable.

**Consequences.**
- The job comes first with a volume of its own (`marketArchive`, off by default, `FileSystemMarketArchive` writing to `/archive`): it catches up the last 7 finished days every night, far inside the 400 days the history keeps. The bucket replaces the volume behind `IMarketArchive` without changing the job.
- **The bucket is an Azure Blob container** (`BlobMarketArchive`, `marketArchive.blobContainer`), since the shared environments run on Azure, written with the identity of the job (`marketArchive.azureClientId` or `azureClientIdSecret`, workload identity, no key anywhere), in an account the `azure-foundations` chart declares. A day is written to a temporary file first and uploaded whole: writing straight into the blob would commit half a day when the export is interrupted. The volume stays for a cluster without Azure; an S3 bucket would be one more implementation of the port, written when an environment needs it.
- The traded seconds of the venues are archived beside the ticks and the samples (`kind=traded-volume`, decision 0055); the job exports every kind the archive knows, so a new kind is never left out.
- One more job, a bucket per shared environment, network policies, helm-unittest cases.
- The export runs before the retention drops a day: its schedule and the retention are read together, and the export of a day is checked before the day may be dropped.
- Fixtures add binary files to the repository; a recorded day is kept small (one underlying, a few hours) and reviewed like any test data.
