# Changelog

## [0.1.3] - 2026-11-30
- Register UTC clock and restricted worker identity following DholeConfigService. Fix dependency injection failure identified by the new real startup test.

## [0.1.2] - 2026-11-30
- Verify PostgreSQL migrations and Redis readiness, exercise real API startup/restart and JWT scopes in CI, provision only the environment-isolated Analytics database and verify anonymous denial on deployment.

## [0.1.1] - 2026-11-30
- Pin .NET SDK to major 10 and report runtime version from assembly metadata. Verify the expected deployment version dynamically. Document package grant and readiness prerequisites.

## [0.1.0] - 2026-11-30
- Foundation candidate: Config-style layers, authenticated API, PostgreSQL messaging model, Redis workers, readiness and deployment templates. No business datasets enabled.
