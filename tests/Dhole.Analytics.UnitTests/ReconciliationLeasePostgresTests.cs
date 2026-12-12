using Dhole.Analytics.Contracts.Ingestion;
using Dhole.Analytics.Persistence.DbContexts;
using Dhole.Analytics.Persistence.Ingestion;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Npgsql;

[TestClass]
public sealed class ReconciliationLeasePostgresTests
{
    [TestMethod]
    [TestCategory("Postgres")]
    public async Task LeaseIsExclusiveAndExpiredOwnerCannotReleaseNewLease()
    {
        var cs=Environment.GetEnvironmentVariable("ANALYTICS_PROJECTION_TEST_DB")
            ?? throw new InvalidOperationException("Postgres test configuration required.");
        await using var migration=new ServiceDbContext(new DbContextOptionsBuilder<ServiceDbContext>().UseNpgsql(cs).Options);
        await migration.Database.MigrateAsync();
        var evt=new DirtyRecordEventV1(Guid.NewGuid(),"DholeCRMService","crm.analytics.record.changed.v1",
            1,DateTimeOffset.UtcNow,"account",Guid.NewGuid(),"updated");
        Assert.IsTrue(await new DirtyRecordReceiptStore(cs).RecordAsync(evt));
        var a=new ReconciliationLeaseStore(cs);
        var b=new ReconciliationLeaseStore(cs);
        var claims=await Task.WhenAll(a.ClaimAsync(evt.SourceService,100,60),b.ClaimAsync(evt.SourceService,100,60));
        var first=claims.SelectMany(x=>x).Single(x=>x.EventId==evt.EventId);
        await using var db=new NpgsqlConnection(cs);
        await db.OpenAsync();
        try
        {
            await using(var expire=new NpgsqlCommand("""
UPDATE analytics.ingestion_change_receipts SET lease_expires_at_utc=now()-interval '1 second'
WHERE event_id=@id
""",db))
            {
                expire.Parameters.AddWithValue("id",evt.EventId);
                await expire.ExecuteNonQueryAsync();
            }
            var second=(await b.ClaimAsync(evt.SourceService,100,60)).Single(x=>x.EventId==evt.EventId);
            Assert.AreEqual(2,second.Attempt);
            Assert.AreNotEqual(first.Token,second.Token);
            Assert.IsFalse(await a.RetryAsync(first));
            Assert.IsTrue(await b.RetryAsync(second));
            Assert.IsFalse((await a.ClaimAsync(evt.SourceService,100,60)).Any(x=>x.EventId==evt.EventId));
        }
        finally
        {
            await using var cleanup=new NpgsqlCommand("DELETE FROM analytics.ingestion_change_receipts WHERE event_id=@id",db);
            cleanup.Parameters.AddWithValue("id",evt.EventId);
            await cleanup.ExecuteNonQueryAsync();
        }
    }
}
