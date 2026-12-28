# 0078 — The decision log is archived where nobody can change it

**Status.** Proposed on 28 December 2026.

**Context.** The decisions of the settled requests (who priced, shifted, pulled, rejected, traded, and when) are kept in PostgreSQL and exported on demand (`GET /v1/requests/decisions`). Whoever administers that database can rewrite them, and nothing would show it. The market archive (decision 0054) does not help: its files can be replaced.

**Decision.** Every night, a job of the request history (`RequestHistory.Api --archive-decision-log`, chart `decisionLogArchive`) writes each finished day as a CSV file into an Azure Blob container of an account of its own.

- **A file is never written over.** Its name carries the SHA-256 of its content (`day=2026-12-26/decisions-<digest>.csv`). The same day read again gives the same name, so nothing is written; a request archived late gives another name, so a second, complete file is added beside the first and the job logs a warning. Any replica may run the job.
- **The storage refuses changes.** The account is created with a time-based retention on every file: five years by default (`decisionLogArchive.daysKept`), during which nobody deletes or replaces it, administrators included.
- **The retention starts unlocked.** Azure then still lets an administrator shorten it. Locking it (`decisionLogArchive.locked`) closes that door and cannot be undone, whatever the storage costs; it is a decision of the maintainer, taken once the export has run for some time.
- **An account apart from the market archive.** Retention is set when the account is created and covers all of it; market files do not need it.
- **No volume as a fallback.** A disk of the cluster can be rewritten, so it would only look like an archive.
- **A quiet day is written too**, with its header alone: a day without a file is a day the job missed.

**Consequences.** Two files for one day mean a late request, a new release that changed the format of the export within the last seven days, or a change made in the database: the warning is to be read. A change made more than seven days after the fact is not noticed by the job, but the file still holds what was true. The log covers the settled requests; forced parameters, desk marks and halts of the desk keep their own history and are not in it yet.
