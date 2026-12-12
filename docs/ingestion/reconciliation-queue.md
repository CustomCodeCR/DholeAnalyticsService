# Owner reconciliation queue

Dirty hints are persisted before Redis ACK. The internal queue now supports source-specific bounded batches, atomic exclusive leases with SKIP LOCKED, expired lease recovery, fencing tokens and bounded exponential backoff. It does not expose or query business facts. A failed attempt is never marked reconciled.

An owner-specific authorized export contract, explicit company and record policy, monotonic revision/tombstone and atomic projection+receipt completion are required before any reconciler can run. No background worker is registered yet; do not enable this as a data source. CI tests use PostgreSQL only.
