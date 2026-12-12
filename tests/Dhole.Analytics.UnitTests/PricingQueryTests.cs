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
        [company], ["company_id", "sale_id", "accepted_at", "accepted_month_cr", "sale_usd", "cost_usd"], true);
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

    [TestMethod]
    public void HistoricalPlanBindsBothCutoffsAndDoesNotResurrectCancelledSales()
    {
        var cutoff=new DateTimeOffset(2026,12,1,0,0,0,TimeSpan.Zero);
        var plan=PricingSalesQueryPlanner.Build(Query() with { AsOfUtc=cutoff, KnownAtUtc=cutoff.AddDays(1) },Access(Guid.NewGuid()));
        StringAssert.Contains(plan.Sql,"DISTINCT ON (company_id, sale_id)");
        StringAssert.Contains(plan.Sql,"business_updated_at_utc <=");
        StringAssert.Contains(plan.Sql,"ingested_at_utc <=");
        StringAssert.Contains(plan.Sql,"AS historical_sales WHERE is_reportable_sale = TRUE");
        CollectionAssert.Contains(plan.Parameters.Values.ToArray(),cutoff);
        CollectionAssert.Contains(plan.Parameters.Values.ToArray(),cutoff.AddDays(1));
        Assert.ThrowsExactly<QueryValidationException>(()=>PricingSalesQueryPlanner.Build(Query() with { KnownAtUtc=cutoff },Access(Guid.NewGuid())));
    }

    [TestMethod, TestCategory("Postgres")]
    public async Task HistoricalProjectionUsesLatestEligibleRevisionAndTenantPolicy()
    {
        var cs=Environment.GetEnvironmentVariable("ANALYTICS_PROJECTION_TEST_DB");
        Assert.IsFalse(string.IsNullOrWhiteSpace(cs));
        var options=new DbContextOptionsBuilder<ServiceDbContext>().UseNpgsql(cs!).Options;
        var company=Guid.NewGuid();
        var date=new DateTimeOffset(2026,12,1,3,0,0,TimeSpan.Zero);
        var first=new PricingSaleEventV1(Guid.NewGuid(),PricingSaleEventV1.ExpectedSource,PricingSaleEventV1.ExpectedEventName,1,date,null,
            new(company,Guid.NewGuid(),Guid.NewGuid(),1,date,date,true,200m,100m,100m,0m,0m,0m));
        var cancelled=first with { EventId=Guid.NewGuid(),OccurredAtUtc=date.AddDays(2),
            Snapshot=first.Snapshot with { AggregateVersion=3,BusinessUpdatedAtUtc=date.AddDays(2),IsReportableSale=false } };
        var other=first with { EventId=Guid.NewGuid(),Snapshot=first.Snapshot with { CompanyId=Guid.NewGuid(),SaleUsd=999m } };
        foreach(var message in new[]{cancelled,first,other})
        {
            await using var writeDb=new ServiceDbContext(options);
            await writeDb.Database.MigrateAsync();
            var outcome=await new PricingSaleProjectionStore(writeDb).ApplyAsync(message);
            Assert.IsTrue(outcome is ProjectionOutcome.Applied or ProjectionOutcome.Historical);
        }
        await using var db=new ServiceDbContext(options);
        var executor=new PricingSalesQueryExecutor(db);
        var before=await executor.ExecuteAsync(Query() with { AsOfUtc=date.AddDays(1) },Access(company));
        Assert.AreEqual(1L,before.Rows[0][0]);
        Assert.AreEqual(200m,before.Rows[0][1]);
        var after=await executor.ExecuteAsync(Query() with { AsOfUtc=date.AddDays(2) },Access(company));
        Assert.AreEqual(0L,after.Rows[0][0]);
        var unknown=await executor.ExecuteAsync(Query() with { AsOfUtc=date.AddDays(1),KnownAtUtc=date.AddYears(-1) },Access(company));
        Assert.AreEqual(0L,unknown.Rows[0][0]);
        var quality=await new PricingProjectionDiagnostics(db).InspectAsync(Access(company));
        Assert.AreEqual(1,quality.Count);
        Assert.AreEqual(company,quality[0].CompanyId);
        Assert.AreEqual(1L,quality[0].Sales);
        Assert.AreEqual(1L,quality[0].SalesWithUnobservedVersionSlots);
        Assert.AreEqual(1L,quality[0].UnobservedVersionSlots);
        await Assert.ThrowsExactlyAsync<QueryValidationException>(()=>new PricingProjectionDiagnostics(db).InspectAsync(Access(company) with { SourcePolicyVerified=false }));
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
}
