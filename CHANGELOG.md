## [0.25.0] - 2026-12-02

- Add live owner-authorized CRM credit limit datasets separated by currency and credit contract data. Reuse caller authorization and CRM effective record visibility, not accounting balances. CI and staging pending.

## [0.24.1] - 2026-12-02

- Reconcile accumulated Analytics candidate onto current develop while preserving hosted builds, deployment guard tests and all existing candidate functionality. Original candidate branch retained; CI and staging not yet validated.

## [0.24.0] - 2026-12-02

- Expose live Agent definitions/schedules, Content campaigns and Reports templates through existing owner-authorized Studio adapters. Preserve original caller authorization, allowlisted scalar fields and pagination checks. No credentials, raw configuration or report contents. No warehouse backfill or staging acceptance claimed.

## [0.23.0] - 2026-12-02

- Accept Auth role/scope, create-only AuditLogs, Reports and Notifications metadata hints. Reject sensitive entity kinds. No new fact publication or authorization grant; CI and staging pending.

## [0.22.0] - 2026-12-02

- Accept Storage, Agent and Content owner change hints for approved entities only. Confidential entities excluded. No new fact publication; owner reconciliation and CI/staging pending.

## [0.21.0] - 2026-12-02

- Accept allowlisted AI and DataExtraction job change hints. Reject credentials, prompts, documents and unrelated source/entity pairs. No fact materialization or publication; CI and staging pending.

## [0.20.0] - 2026-12-02

- Add durable reconciliation leases, exclusive source batches, expiry recovery, fenced retries and bounded backoff. Add PostgreSQL concurrency regression coverage. Owner adapters and atomic completion remain pending; no activation or publication.

## [0.19.2] - 2026-12-02

- Add CI integration coverage for the actual warehouse worker with Redis and PostgreSQL: reclaim abandoned messages, ACK durable receipts, deduplicate replay, quarantine malformed envelopes, retain conflicts and future contracts. Test-only isolated stream; no runtime activation. CI and staging pending.

## [0.19.1] - 2026-12-02

- Persist idempotent rejection evidence before ACK of malformed or invalid known warehouse entries. Retain conflicts, unsupported contracts and transient failures pending. Reject duplicate envelope fields; do not store raw payloads or enable ingestion. PostgreSQL regression coverage added; CI and staging pending.

## [0.19.0] - 2026-12-02

- Accept allowlisted Dynamics sync-connection change hints as durable reconciliation receipts, not financial facts. No implicit tenant or entity grants. Producer remains disabled; owner feed integration, CI and staging pending.

## [0.18.0] - 2026-12-02

- Add disabled-by-default warehouse stream consumer for existing typed snapshots and allowlisted dirty-record hints. ACK after durable commit, reclaim pending entries, retain invalid/conflicting entries, persist reconciliation receipts without exposing source facts. Contract and PostgreSQL replay tests added. Owner reconciliation, ACL, stream isolation and end-to-end staging pending.

## [0.17.0] - 2026-12-01

- Add Operations case warehouse candidate contract, PostgreSQL current/history/receipt projections, transactional Inbox/Outbox invalidation, tenant-qualified indexes, microsecond timestamp normalization and migration/integration tests. Producer, Redis consumption, source ACL and publication remain disabled pending owner contract and acceptance. CI/staging pending.

## [0.16.0] - 2026-12-01

- Add explicit typed numeric thresholds and Costa Rica calendar-day formula comparisons; reject incompatible units and invalid dates, preserve nulls and validate both incremental and bounded engines. Candidate CI/staging pending.

## [0.15.0] - 2026-12-01

- Formula engine: AVG_IF, MIN_IF and MAX_IF in both the bounded interpreter and incremental aggregate planner; preserve authorization, units, null semantics, and condition type checks. Add parity and 9,000-row regression coverage. Candidate pending CI and staging.

## [0.14.0] - 2026-12-01

- Stream supported aggregate formulas across approved many-to-one relations with bounded owner-authorized reference indexes (20k per edge, 40k total), existing fact row budget, strict duplicate detection and unique unmatched coverage; preserve existing inner/left semantics. Add regression coverage beyond 5,000 facts. Candidate pending CI and staging.

## [0.13.0] - 2026-12-01

- Add incremental single-source guided COUNT/SUM/AVG/MIN/MAX aggregation over owner-authorized paginated data and the complete commercial-report response (subject to HTTP byte budget); configurable row budget (100,000 default, 1,000,000 hard ceiling), bounded groups and fail-closed source integrity. Add opt-in left many-to-one relations with unique unmatched source coverage and strict cardinality; legacy inner joins remain the default. Support incremental arithmetic and safe division of aggregate leaves, conditional sums/counts, and budgeted exact distinct counts. Median/percentile, unsupported scalar branches and joined queries remain bounded. Push supported Operations duration comparisons and null filters to owner SQL. Add dense rank, additive percent-of-total and running totals before top-N truncation, plus radar and polar-area dashboard validation. CI and staging pending.

## [0.12.0] - 2026-12-01

- Studio: backward-compatible typed filters for text, numeric and local-date comparisons and explicit null checks; preserve owner-authorized field validation and restrict Operations SQL pushdown to supported equality filters. Add regression coverage. Candidate pending CI and staging.

## [0.11.0] - 2026-12-01

- Add owner-authorized many-to-one cross-domain datasets for Operations, CRM and Pricing, CRM activities, conditional SUM_IF, richer date dimensions and structured group keys. Expand query configuration limits and visual contract. Add master-data, user/role, audit, storage, own notifications, email-extraction and AI execution sources using existing owner REST permissions and explicit scalar fields. No raw payloads, credentials or document bodies. No monetary duplication across case grain. Persist private revision history atomically; add sanitized user/role template library, owner revocation and home dashboard preference. Add rich quote/logistics data, active consolidations, team capacity and authorized case labels; push accepted-sales, audit and AI date ranges into owner endpoints. Add grouped ranking, rolling average, previous available group, additive YTD/MTD, goal thresholds, visual-kind validation and dropped-relationship coverage. Add configurable selection of approved many-to-one relationship edges on each base dataset; metadata and execution enforce both source permissions and never accept arbitrary join keys. Add read-only live dashboard grants by user/role with per-read ACL, owner layout revision, fail-closed revocation and safe live definitions. Connect owner-authorized Operations stage history and exact SQL aggregations for supported queries without the Studio 5,000-row source cap. Add company-qualified team/department sharing using the authenticated Operations owner membership endpoint; fail closed on unavailable or revoked membership. Candidate pending CI and staging.

## [0.10.2] - 2026-12-01

- Offload staging image builds to GitHub-hosted CI, verify exact commit artifacts and retain existing host lease and runtime validation. Candidate only; production unchanged.

## [0.10.1] - 2026-12-01

- Route staging and production jobs to dedicated runner labels; coordinate host deployment leases and remove per-deploy image pruning. Preserve existing authorization, migration and readiness checks.

## [0.10.0] - 2026-12-01

- Add source-owner authorized dataset Studio, field metadata, multiple aggregate formulas, dimensions and filters. Fixed allowlisted source adapters, original bearer authorization, bounded complete pagination, currency-specific financial datasets, private saved query definitions. Candidate only; no cross-domain joins or historical projection publication.

## [0.9.2] - 2026-12-01

- Define the staging deploy job cache switch explicitly. Fix the observed unset variable before container replacement; retain readiness and SLO reporting.

## [0.9.1] - 2026-12-01

- Optimize staging image builds using warm cache, bounded predeployment build and 300-second SLO measurement. Preserve report designer, migrations and readiness.

## [0.9.0] - 2026-12-01

- Extend private dashboard layouts with authorized report metrics, compatible dimensions, widget filters, sorting, limits, chart kinds and responsive sizes. Existing layouts remain readable; source rows remain with their owner. Candidate pending CI and staging.

## [0.8.0] - 2026-12-01

- Add private, durable dashboard workspaces with typed layout validation, independent create/edit/delete scopes, optimistic revision checks and transactional Outbox invalidation. Persist configuration only, never source rows. Add real restart and isolation tests.

## [0.7.0] - 2026-12-01

- Staging preview: authorized, read-only formula evaluation on explicit fixed synthetic rows. Live data queries, publication and business-event consumers remain disabled. Core catalog and ingestion/query/formula tests retained.

# Changelog

## [0.6.0] - 2026-11-30 (incomplete candidate)
- Implement typed bounded formula parser, AST and decimal interpreter for record/aggregate contexts, financial unit validation, null handling, weighted margin, conditional and statistical functions. Internal only pending effective source authorization and formula persistence/UI.

## [0.5.0] - 2026-11-30 (incomplete candidate)
- Add internal typed Pricing query planner, parameterized PostgreSQL executor, source/field policy gate and real tenant/period integration tests. Add dedicated real staging Gateway acceptance workflow; no public query endpoint or automatic permission grants.

## [0.4.1] - 2026-11-30 (incomplete candidate)
- Align projection money precision, key generation and index names with the EF model snapshot. Reject unrepresentable amounts instead of silently rounding. Add migration drift regression test without disabling EF validation.

## [0.4.0] - 2026-11-30 (incomplete candidate)
- Add proposed typed Pricing sale snapshot V1, durable versioned projection, receipt, Inbox/Outbox transaction and real PostgreSQL regression tests. No producer or stream consumption enabled; publication pending reconciliation.

## [0.3.0] - 2026-11-30 (incomplete candidate)
- Persist immutable catalog draft revisions with optimistic concurrency, CQRS metadata and admin routes, permission-filtered discovery, and transactional minimal Outbox invalidation. Add actual API/DB restart, denial and conflict tests. Publication and business-data projections remain disabled pending source evidence.

## [0.2.0] - 2026-11-30 (incomplete candidate)
- Start phase 01 source inventory and versioned semantic domain definitions, schema validation and fail-closed metadata field/metric visibility. No persistence/API publication or business data enabled. CI and foundation staging pending; do not release independently.

## [0.1.3] - 2026-11-30
- Register UTC clock and restricted worker identity following DholeConfigService. Fix dependency injection failure identified by the new real startup test.

## [0.1.2] - 2026-11-30
- Verify PostgreSQL migrations and Redis readiness, exercise real API startup/restart and JWT scopes in CI, provision only the environment-isolated Analytics database and verify anonymous denial on deployment.

## [0.1.1] - 2026-11-30
- Pin .NET SDK to major 10 and report runtime version from assembly metadata. Verify the expected deployment version dynamically. Document package grant and readiness prerequisites.

## [0.1.0] - 2026-11-30
- Foundation candidate: Config-style layers, authenticated API, PostgreSQL messaging model, Redis workers, readiness and deployment templates. No business datasets enabled.
