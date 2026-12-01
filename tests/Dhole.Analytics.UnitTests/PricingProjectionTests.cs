using Dhole.Analytics.Application.Ingestion;
using Dhole.Analytics.Contracts.Ingestion;
using Dhole.Analytics.Persistence.DbContexts;
using Dhole.Analytics.Persistence.Ingestion;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public sealed class PricingProjectionTests
{
    private static PricingSaleEventV1 Event()
    {
        var date = new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);
        return new(Guid.NewGuid(), PricingSaleEventV1.ExpectedSource, PricingSaleEventV1.ExpectedEventName, 1,
            date.AddDays(1), null, new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1,
                date, date, true, 2500m, 2000m, 500m, 1250000m, 1000000m, 250000m));
    }

    [TestMethod]
    public void OriginalAcceptanceAndVersionCannotBeRewritten()
    {
        var e = Event();
        Assert.IsTrue(PricingSaleProjectionRules.IsValid(e));
        var next = e.Snapshot with { AggregateVersion = 2, SaleUsd = 2800m };
        Assert.AreEqual(ProjectionOutcome.Applied, PricingSaleProjectionRules.Decide(e.Snapshot, null, next));
        Assert.AreEqual(ProjectionOutcome.Historical, PricingSaleProjectionRules.Decide(next, null, e.Snapshot));
        Assert.AreEqual(ProjectionOutcome.Duplicate, PricingSaleProjectionRules.Decide(next, e.Snapshot, e.Snapshot));
        Assert.AreEqual(ProjectionOutcome.Conflict, PricingSaleProjectionRules.Decide(next, null,
            next with { AggregateVersion = 3, OriginalAcceptedAtUtc = next.OriginalAcceptedAtUtc.AddDays(5) }));
        Assert.AreEqual(ProjectionOutcome.Conflict, PricingSaleProjectionRules.Decide(next, next, next with { SaleUsd = 999m }));
        Assert.IsFalse(PricingSaleProjectionRules.IsValid(e with { SourceService = "DholeOperationsService" }));
    }

    [TestMethod, TestCategory("Postgres")]
    public async Task DurableProjectionPreservesAcceptanceAndDeduplicatesAcrossScopes()
    {
        var cs = Environment.GetEnvironmentVariable("ANALYTICS_PROJECTION_TEST_DB");
        Assert.IsFalse(string.IsNullOrWhiteSpace(cs), "CI-only database required");
        var options = new DbContextOptionsBuilder<ServiceDbContext>().UseNpgsql(cs!).Options;
        var first = Event();
        var second = first with { EventId = Guid.NewGuid(), OccurredAtUtc = first.OccurredAtUtc.AddDays(4),
            Snapshot = first.Snapshot with { AggregateVersion = 2, SaleUsd = 2800m, UtilityUsd = 800m,
                BusinessUpdatedAtUtc = first.Snapshot.BusinessUpdatedAtUtc.AddDays(5) } };
        // Apply latest revision first: late original revision must remain in history without changing current.
        await using (var db = new ServiceDbContext(options))
        {
            await db.Database.MigrateAsync();
            Assert.AreEqual(ProjectionOutcome.Applied, await new PricingSaleProjectionStore(db).ApplyAsync(second));
        }
        await using (var db = new ServiceDbContext(options))
            Assert.AreEqual(ProjectionOutcome.Historical, await new PricingSaleProjectionStore(db).ApplyAsync(first));
        await using (var db = new ServiceDbContext(options))
            Assert.AreEqual(ProjectionOutcome.Duplicate, await new PricingSaleProjectionStore(db).ApplyAsync(second));
        await using (var db = new ServiceDbContext(options))
        {
            var current = await db.PricingSalesCurrent.SingleAsync(x => x.CompanyId == first.Snapshot.CompanyId && x.SaleId == first.Snapshot.SaleId);
            Assert.AreEqual(2800m, current.SaleUsd);
            Assert.AreEqual(first.Snapshot.OriginalAcceptedAtUtc, current.OriginalAcceptedAtUtc);
            Assert.AreEqual(2L, current.AggregateVersion);
            Assert.AreEqual(2, await db.PricingSaleRevisions.CountAsync(x => x.CompanyId == first.Snapshot.CompanyId && x.SaleId == first.Snapshot.SaleId));
            Assert.AreEqual(2, await db.PricingSaleReceipts.CountAsync(x => x.CompanyId == first.Snapshot.CompanyId && x.SaleId == first.Snapshot.SaleId));
            Assert.AreEqual(2, await db.InboxMessages.CountAsync(x => x.EventId == first.EventId || x.EventId == second.EventId));
            Assert.AreEqual(ProjectionOutcome.Conflict, await new PricingSaleProjectionStore(db).ApplyAsync(second with { Snapshot = second.Snapshot with { SaleUsd = 999m } }));
        }
    }
}
