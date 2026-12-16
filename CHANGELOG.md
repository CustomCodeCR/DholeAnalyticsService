## [1.1.3] - 2026-12-15

- Align component and native build metadata with coordinated Dhole 7.9.5 recovery; preserve existing application behavior and require CI/staging before production promotion.

## [1.1.2] - 2026-12-14

- Add functional worker readiness from real outbox processing cycles and existing native health checks; publish a bounded local snapshot without exposing network ports. CI and staging pending.

## [1.1.1] - 2026-12-13

- Align HTTP/1 and HTTP/2 request header limits with the bounded 128 KiB granular JWT budget used by Gateway and Auth. Retain all existing authorization, realtime and request body limits. CI/staging pending.

## [1.1.0] - 2026-12-12 (partial candidate; not deployable)

- Isolate six status/workspace/formula/Studio endpoints. Preserve owner, per-dashboard CRUD checks, source and field ACLs, custom formula capability, runtime-only production gating and realtime contracts. Add independent JWT and handler tests.

## [1.0.1] - 2026-12-12 (partial candidate; not deployable)

- Update actual JWT integration smoke to exercise new catalog scopes and reject legacy and cross-action grants without weakening enforcement.

## [1.0.0] - 2026-12-12 (partial candidate; not deployable)

- Separate six semantic catalog endpoint scopes; preserve source, field and metric visibility, runtime-only production gating, and coordinate equivalent Auth grants.

## [0.12.0] - 2026-12-11

- MINOR: internal bitemporal Pricing sales query cutoffs, CR calendar dimensions and authorized projection version-gap diagnostics with PostgreSQL regression tests. No publication, event ingestion or reconciliation claims.

## [0.11.0] - 2026-12-11

- MINOR: add week, quarter and year dimensions and validated Studio comparison, contains and null filters. Preserve legacy equality, source authorization, query bounds and private workspaces. Historical warehouse ingestion and cross-domain publication remain pending.

## [0.10.3] - 2026-12-06

- PATCH: add tested internal runtime-only production deployment with PostgreSQL/Redis health, no business API routes and existing outbox worker. Preserve staging business features; authenticated production exposure remains a separate release.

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
