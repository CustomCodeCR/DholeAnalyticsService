# Analytics deployment
1. Add ANALYTICS_DB=dhole_analytics and ANALYTICS_HTTP_URL=http://analytics-api:8080 to /opt/dhole/.env and /opt/dhole/.env.staging. Keep existing JWT, PostgreSQL and Redis settings. Do not publish secrets.
2. Create an empty dhole_analytics database in each environment's own PostgreSQL server, owned by the existing service DB principal. Never use production as the staging database.
3. Merge coordinated DholeSystem compose changes first after CI. Verify package read access and runner labels self-hosted/linux/x64/dhole. Configure production environment approval.
4. Merge Analytics to develop, verify API readiness and worker runtime. Validate auth, outbox/inbox and source event contracts before promoting to master. No business data enabled by this foundation.
5. Gateway and Auth registration, business event consumers, SignalR delivery and dashboard UI are separate next steps; status is internal only until then.

## Package access
The repository GITHUB_TOKEN must have read permission on each CustomCodeFramework package and transitive dependency. Grant repository access in GitHub Packages > Package settings > Manage Actions access. Do not copy personal tokens or server secrets into files or workflow logs. CI NU1301/403 is a release blocker, not a reason to bypass validation.

## Foundation runtime acceptance
CI uses isolated PostgreSQL and Redis containers, verifies startup twice and tests 401/403/200. Deployment checks PostgreSQL and Redis readiness and anonymous denial; authenticated Gateway staging acceptance remains required. Database provisioning refuses ambiguous containers and cross-environment networks; no reset or DROP.
