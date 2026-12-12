using System.Security.Claims;
using System.Text.Json;
using Dhole.Analytics.Application.Ingestion;
using Dhole.Analytics.Application.Queries;
using Dhole.Analytics.Contracts.Ingestion;
using Dhole.Analytics.Contracts.Queries;
using Dhole.Analytics.Persistence.DbContexts;
using Dhole.Analytics.Persistence.Ingestion;
using Dhole.Analytics.Persistence.Queries;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public sealed class PricingQueryTests
{
    private static VerifiedPricingAccess Access(Guid company, bool financial = true) => new(
        new ClaimsPrincipal(new ClaimsIdentity((financial
            ? new[] { "analytics.datasource.query", "pricing.rate-request.view-all", "pricing.cost.view" }
            : new[] { "analytics.datasource.query", "pricing.rate-request.view-all" })
            .Select(s => new Claim("scope", s)), "jwt")),
        [company], ["company_id", "sale_id", "accepted_at", "accepted_month_cr", "accepted_day_cr", "accepted_week_cr", "accepted_quarter_cr", "accepted_year_cr", "sale_usd", "cost_usd"], true);
    private static AnalyticsQuery Query() => new(1, "pricing.sales", 1, [],
        [new("sales_count", null, AggregateFunction.Count), new("sales_total", "sale_usd", AggregateFunction.Sum)]);

    [TestMethod]
    public void PlansUseOnlyAllowlistedSqlAndBindAllInputs()
    {
        var company = Guid.NewGuid();
        var other = Guid.NewGuid();
        var request = Query() with { Dimensions = ["accepted_month_cr"], Filter =
            new(FilterOperator.Equal, "company_id", [JsonSerializer.SerializeToElement(other)]) };
        var plan = PricingSalesQueryPlanner.Build(request, Access(company));
        StringAssert.Contains(plan.Sql, "company_id = ANY(@companies)");
        StringAssert.Contains(plan.Sql, "America/Costa_Rica");
        Assert.IsFalse(plan.Sql.Contains(other.ToString(), StringComparison.Ordinal));
        CollectionAssert.Contains(plan.Parameters.Values.ToArray(), other);
        Assert.AreEqual(company, ((Guid[])plan.Parameters["companies"])[0]);
        Assert.ThrowsExactly<QueryValidationException>(() => PricingSalesQueryPlanner.Build(
            request with { Dimensions = ["sale_id; DROP TABLE analytics.pricing_sales_current"] }, Access(company)));
        Assert.ThrowsExactly<QueryValidationException>(() => PricingSalesQueryPlanner.Build(Query(), Access(company, false)));
        Assert.ThrowsExactly<QueryValidationException>(() => PricingSalesQueryPlanner.Build(Query(), Access(company) with { SourcePolicyVerified = false }));
        Assert.ThrowsExactly<QueryValidationException>(() => PricingSalesQueryPlanner.Build(Query() with { Limit = 501 }, Access(company)));
    }

    [TestMethod, TestCategory("Postgres")]
    public async Task QueryOnlyCountsAuthorizedCompanyAndCurrentReportableSales()
    {
        var cs = Environment.GetEnvironmentVariable("ANALYTICS_PROJECTION_TEST_DB");
        Assert.IsFalse(string.IsNullOrWhiteSpace(cs));
        var options = new DbContextOptionsBuilder<ServiceDbContext>().UseNpgsql(cs!).Options;
        var company = Guid.NewGuid(); var other = Guid.NewGuid();
        var date = new DateTimeOffset(2026, 12, 1, 3, 0, 0, TimeSpan.Zero);
        PricingSaleEventV1 Make(Guid owner, decimal value, bool active) => new(Guid.NewGuid(),
            PricingSaleEventV1.ExpectedSource, PricingSaleEventV1.ExpectedEventName, 1, date.AddDays(1), null,
            new(owner, Guid.NewGuid(), Guid.NewGuid(), 1, date, date, active, value, 100m, value - 100m, 0m, 0m, 0m));
        foreach (var e in new[] { Make(company, 2800m, true), Make(company, 900m, false), Make(other, 9999m, true) })
        {
            await using var writeDb = new ServiceDbContext(options);
            await writeDb.Database.MigrateAsync();
            Assert.AreEqual(ProjectionOutcome.Applied, await new PricingSaleProjectionStore(writeDb).ApplyAsync(e));
        }
        await using var db = new ServiceDbContext(options);
        var executor = new PricingSalesQueryExecutor(db);
        var result = await executor.ExecuteAsync(Query() with { Dimensions = ["accepted_month_cr"] }, Access(company));
        Assert.AreEqual(1, result.Rows.Count);
        Assert.AreEqual(11, ((DateTime)result.Rows[0][0]!).Month, "December UTC must close in November CR");
        Assert.AreEqual(1L, result.Rows[0][1]);
        Assert.AreEqual(2800m, result.Rows[0][2]);
        var denied = await executor.ExecuteAsync(Query() with { Filter = new(FilterOperator.Equal, "company_id",
            [JsonSerializer.SerializeToElement(other)]) }, Access(company));
        Assert.AreEqual(0L, denied.Rows[0][0]);
        Assert.IsNull(denied.Rows[0][1]);
    }

    [TestMethod]
    public void HistoricalPlanUsesBoundCutoffAndAuthorizedCalendarFields()
    {
        var company = Guid.NewGuid();
        var cutoff = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.FromHours(-6));
        var request = Query() with { AsOfUtc = cutoff, Dimensions = ["accepted_week_cr", "accepted_quarter_cr", "accepted_year_cr"] };
        var plan = PricingSalesQueryPlanner.Build(request, Access(company));
        StringAssert.Contains(plan.Sql, "SELECT DISTINCT ON (company_id, sale_id)");
        StringAssert.Contains(plan.Sql, "business_updated_at_utc <= @cutoff");
        StringAssert.Contains(plan.Sql, "aggregate_version DESC) AS historical_sales WHERE is_reportable_sale = TRUE");
        Assert.AreEqual(cutoff.ToUniversalTime(), (DateTimeOffset)plan.Parameters["cutoff"]);
        Assert.ThrowsExactly<QueryValidationException>(() => PricingSalesQueryPlanner.Build(request,
            Access(company) with { SourcePolicyVerified = false }));
        Assert.ThrowsExactly<QueryValidationException>(() => PricingSalesQueryPlanner.Build(request,
            Access(company) with { AllowedFields = ["sale_usd"] }));
        Assert.ThrowsExactly<QueryValidationException>(() => PricingSalesQueryPlanner.Build(
            request with { AsOfUtc = default(DateTimeOffset) }, Access(company)));
        StringAssert.Contains(PricingSalesQueryPlanner.Build(Query(), Access(company)).Sql, "analytics.pricing_sales_current");
    }

    [TestMethod, TestCategory("Postgres")]
    public async Task HistoricalCutoffDoesNotResurrectCancelledSalesOrLeakOtherCompanies()
    {
        var cs = Environment.GetEnvironmentVariable("ANALYTICS_PROJECTION_TEST_DB");
        Assert.IsFalse(string.IsNullOrWhiteSpace(cs));
        var options = new DbContextOptionsBuilder<ServiceDbContext>().UseNpgsql(cs!).Options;
        var company = Guid.NewGuid(); var other = Guid.NewGuid(); var sale = Guid.NewGuid(); var option = Guid.NewGuid();
        var date = new DateTimeOffset(2026, 11, 30, 18, 0, 0, TimeSpan.Zero);
        PricingSaleEventV1 Make(Guid owner, Guid id, long version, int day, bool active, decimal amount) =>
            new(Guid.NewGuid(), PricingSaleEventV1.ExpectedSource, PricingSaleEventV1.ExpectedEventName, 1,
                date.AddDays(day), null, new(owner, id, option, version, date, date.AddDays(day), active,
                amount, 0m, amount, 0m, 0m, 0m));
        // Deliver the cancellation before earlier revisions to exercise late arrivals.
        foreach (var e in new[] { Make(company, sale, 3, 3, false, 300m),
            Make(company, sale, 1, 0, true, 100m), Make(company, sale, 2, 2, true, 200m),
            Make(other, Guid.NewGuid(), 1, 0, true, 9999m) })
        {
            await using var writeDb = new ServiceDbContext(options);
            await writeDb.Database.MigrateAsync();
            var outcome = await new PricingSaleProjectionStore(writeDb).ApplyAsync(e);
            Assert.IsTrue(outcome is ProjectionOutcome.Applied or ProjectionOutcome.Historical);
        }
        await using var db = new ServiceDbContext(options);
        var executor = new PricingSalesQueryExecutor(db);
        var early = await executor.ExecuteAsync(Query() with { AsOfUtc = date }, Access(company));
        Assert.AreEqual(1L, early.Rows[0][0]); Assert.AreEqual(100m, early.Rows[0][1]);
        var revised = await executor.ExecuteAsync(Query() with { AsOfUtc = date.AddDays(2) }, Access(company));
        Assert.AreEqual(200m, revised.Rows[0][1]);
        var cancelled = await executor.ExecuteAsync(Query() with { AsOfUtc = date.AddDays(3) }, Access(company));
        Assert.AreEqual(0L, cancelled.Rows[0][0]); Assert.IsNull(cancelled.Rows[0][1]);
        var foreign = await executor.ExecuteAsync(Query() with { AsOfUtc = date, Filter = new(FilterOperator.Equal,
            "company_id", [JsonSerializer.SerializeToElement(other)]) }, Access(company));
        Assert.AreEqual(0L, foreign.Rows[0][0]);
        var current = await executor.ExecuteAsync(Query(), Access(company));
        Assert.AreEqual(0L, current.Rows[0][0]);
    }

    [TestMethod, TestCategory("Postgres")]
    public async Task ProjectionDiagnosticsReportsObservedGapsAndLateArrivalInvalidations()
    {
        var cs = Environment.GetEnvironmentVariable("ANALYTICS_PROJECTION_TEST_DB");
        Assert.IsFalse(string.IsNullOrWhiteSpace(cs));
        var options = new DbContextOptionsBuilder<ServiceDbContext>().UseNpgsql(cs!).Options;
        var company = Guid.NewGuid(); var other = Guid.NewGuid(); var empty = Guid.NewGuid();
        var sale = Guid.NewGuid(); var option = Guid.NewGuid(); var correlation = Guid.NewGuid().ToString();
        var date = new DateTimeOffset(2026, 11, 30, 18, 0, 0, TimeSpan.Zero);
        PricingSaleEventV1 Make(Guid owner, Guid id, long version) =>
            new(Guid.NewGuid(), PricingSaleEventV1.ExpectedSource, PricingSaleEventV1.ExpectedEventName, 1,
                date.AddDays(version), correlation, new(owner, id, option, version, date,
                date.AddDays(version), true, 100m, 0m, 100m, 0m, 0m, 0m));
        async Task<ProjectionOutcome> Apply(PricingSaleEventV1 e)
        {
            await using var db = new ServiceDbContext(options);
            await db.Database.MigrateAsync();
            return await new PricingSaleProjectionStore(db).ApplyAsync(e);
        }
        var latest = Make(company, sale, 9);
        var earliest = Make(company, sale, 7);
        Assert.AreEqual(ProjectionOutcome.Applied, await Apply(latest));
        Assert.AreEqual(ProjectionOutcome.Historical, await Apply(earliest));
        Assert.AreEqual(ProjectionOutcome.Duplicate, await Apply(earliest));
        Assert.AreEqual(ProjectionOutcome.Applied, await Apply(Make(other, Guid.NewGuid(), 1)));
        await using var readDb = new ServiceDbContext(options);
        var diagnostics = new PricingProjectionDiagnostics(readDb);
        var allowed = Access(company) with { CompanyIds = [company, empty] };
        var rows = await diagnostics.ReadAsync(allowed);
        Assert.AreEqual(2, rows.Count);
        var health = rows.Single(x => x.CompanyId == company);
        Assert.AreEqual(1L, health.SalesObserved);
        Assert.AreEqual(2L, health.RevisionsObserved);
        Assert.AreEqual(1L, health.SalesWithInternalGaps);
        Assert.AreEqual(1m, health.UnobservedVersionsWithinRange);
        Assert.AreEqual(2L, health.ReceiptsObserved);
        Assert.IsNotNull(health.LastIngestedAtUtc);
        Assert.IsNull(rows.Single(x => x.CompanyId == empty).LastIngestedAtUtc);
        Assert.IsFalse(rows.Any(x => x.CompanyId == other));
        try
        {
            await diagnostics.ReadAsync(allowed with { SourcePolicyVerified = false });
            Assert.Fail("Unverified source policy must be rejected");
        }
        catch (QueryValidationException ex) { Assert.AreEqual("query.source.forbidden", ex.Code); }
        var payloads = await readDb.OutboxMessages.AsNoTracking()
            .Where(x => x.CorrelationId == correlation && x.EventName == "analytics.projection.invalidated.v1")
            .Select(x => x.PayloadJson).ToListAsync();
        var companyPayloads = payloads.Select(x => JsonSerializer.Deserialize<JsonElement>(x))
            .Where(x => x.GetProperty("companyId").GetGuid() == company).ToArray();
        Assert.AreEqual(2, companyPayloads.Length);
        var late = companyPayloads.Single(x => x.GetProperty("historicalOnly").GetBoolean());
        Assert.AreEqual(9L, late.GetProperty("aggregateVersion").GetInt64());
        Assert.AreEqual(7L, late.GetProperty("revisionVersion").GetInt64());
        Assert.AreEqual(ProjectionOutcome.Historical, await Apply(Make(company, sale, 8)));
        var reconciled = (await diagnostics.ReadAsync(allowed)).Single(x => x.CompanyId == company);
        Assert.AreEqual(0m, reconciled.UnobservedVersionsWithinRange);
        Assert.AreEqual(3L, reconciled.RevisionsObserved);
    }
}
