using Dhole.Analytics.Application.Ingestion;
using Dhole.Analytics.Contracts.Ingestion;
using Dhole.Analytics.Persistence.DbContexts;
using Dhole.Analytics.Persistence.Ingestion;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public sealed class OperationsCaseProjectionTests
{
    private static OperationsCaseEventV1 Event()
    {
        var date = new DateTimeOffset(2026,12,1,12,0,0,TimeSpan.Zero).AddTicks(7);
        return new(Guid.NewGuid(),OperationsCaseEventV1.ExpectedSource,OperationsCaseEventV1.ExpectedEventName,1,
            date.AddHours(1),null,new(Guid.NewGuid(),Guid.NewGuid(),1,"IDTRA13001",Guid.NewGuid(),null,null,
                "FCL","PENDING_VALIDATION","MANUAL","CR","PA",date,date));
    }

    [TestMethod]
    public void RejectsInvalidSourceTenantAndVersions()
    {
        var e=Event();
        Assert.IsTrue(OperationsCaseProjectionRules.IsValid(e));
        Assert.IsFalse(OperationsCaseProjectionRules.IsValid(e with { SourceService="DholePricingService" }));
        Assert.IsFalse(OperationsCaseProjectionRules.IsValid(e with { Snapshot=e.Snapshot with { CompanyId=Guid.Empty } }));
        Assert.IsFalse(OperationsCaseProjectionRules.IsValid(e with { Snapshot=e.Snapshot with { AggregateVersion=0 } }));
        Assert.IsFalse(OperationsCaseProjectionRules.IsValid(e with { Snapshot=e.Snapshot with { Status="x\n" } }));
        var n=OperationsCaseProjectionRules.Normalize(e);
        Assert.AreEqual(0L,n.Snapshot.CreatedAtUtc.Ticks%10);
        Assert.AreEqual(ProjectionOutcome.Conflict,OperationsCaseProjectionRules.Decide(e.Snapshot,null,e.Snapshot with { AggregateVersion=2,CreatedAtUtc=e.Snapshot.CreatedAtUtc.AddDays(1) }));
    }

    [TestMethod, TestCategory("Postgres")]
    public async Task ReplaysLateHistoryAndIsolatesCompaniesWithDurableReceipts()
    {
        var cs=Environment.GetEnvironmentVariable("ANALYTICS_PROJECTION_TEST_DB");
        Assert.IsFalse(string.IsNullOrWhiteSpace(cs));
        var options=new DbContextOptionsBuilder<ServiceDbContext>().UseNpgsql(cs!).Options;
        var first=Event();
        var second=first with { EventId=Guid.NewGuid(), Snapshot=first.Snapshot with { AggregateVersion=2,Status="IN_TRANSIT",UpdatedAtUtc=first.Snapshot.UpdatedAtUtc.AddMinutes(10) } };
        var other=first with { EventId=Guid.NewGuid(),Snapshot=first.Snapshot with { CompanyId=Guid.NewGuid() } };
        await using(var db=new ServiceDbContext(options))
        {
            await db.Database.MigrateAsync();
            Assert.AreEqual(ProjectionOutcome.Applied,await new OperationsCaseProjectionStore(db).ApplyAsync(second));
        }
        await using(var db=new ServiceDbContext(options))
            Assert.AreEqual(ProjectionOutcome.Historical,await new OperationsCaseProjectionStore(db).ApplyAsync(first));
        await using(var db=new ServiceDbContext(options))
            Assert.AreEqual(ProjectionOutcome.Applied,await new OperationsCaseProjectionStore(db).ApplyAsync(other));
        await using(var db=new ServiceDbContext(options))
        {
            Assert.AreEqual(ProjectionOutcome.Duplicate,await new OperationsCaseProjectionStore(db).ApplyAsync(second));
            Assert.AreEqual(ProjectionOutcome.Conflict,await new OperationsCaseProjectionStore(db).ApplyAsync(second with { Snapshot=second.Snapshot with { Status="CLOSED" } }));
            var current=await db.OperationsCasesCurrent.SingleAsync(x=>x.CompanyId==first.Snapshot.CompanyId&&x.CaseId==first.Snapshot.CaseId);
            Assert.AreEqual("IN_TRANSIT",current.Status);
            Assert.AreEqual(2L,current.AggregateVersion);
            Assert.AreEqual(2,await db.OperationsCaseRevisions.CountAsync(x=>x.CompanyId==first.Snapshot.CompanyId&&x.CaseId==first.Snapshot.CaseId));
            Assert.AreEqual(2,await db.OperationsCaseReceipts.CountAsync(x=>x.CompanyId==first.Snapshot.CompanyId&&x.CaseId==first.Snapshot.CaseId));
            Assert.AreEqual(3,await db.InboxMessages.CountAsync(x=>x.EventId==first.EventId||x.EventId==second.EventId||x.EventId==other.EventId));
            Assert.AreEqual(2,await db.OperationsCasesCurrent.CountAsync(x=>x.CaseId==first.Snapshot.CaseId));
        }
        // Same aggregate version with a new event ID is idempotent even after PostgreSQL roundtrip.
        await using(var db=new ServiceDbContext(options))
            Assert.AreEqual(ProjectionOutcome.Duplicate,await new OperationsCaseProjectionStore(db).ApplyAsync(second with { EventId=Guid.NewGuid() }));
    }
}
