using Dhole.Analytics.Contracts.Ingestion;
using Dhole.Analytics.Persistence.DbContexts;
using Dhole.Analytics.Persistence.Ingestion;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Npgsql;

[TestClass]
public sealed class DirtyRecordReceiptPostgresTests
{
    [TestMethod]
    [TestCategory("Postgres")]
    public async Task ReplaysAreDurableAndConflictingIdentityIsRejected()
    {
        var cs=Environment.GetEnvironmentVariable("ANALYTICS_PROJECTION_TEST_DB")
            ?? throw new InvalidOperationException("Postgres test configuration required.");
        await using var db=new ServiceDbContext(new DbContextOptionsBuilder<ServiceDbContext>().UseNpgsql(cs).Options);
        await db.Database.MigrateAsync();
        var store=new DirtyRecordReceiptStore(cs);
        var value=new DirtyRecordEventV1(Guid.NewGuid(),"DholePricingService","pricing.analytics.record.changed.v1",1,
            DateTimeOffset.UtcNow,"rate",Guid.NewGuid(),"updated");
        Assert.IsTrue(await store.RecordAsync(value));
        Assert.IsTrue(await new DirtyRecordReceiptStore(cs).RecordAsync(value));
        Assert.IsFalse(await store.RecordAsync(value with {Action="deleted"}));
        await using var connection=new NpgsqlConnection(cs);
        await connection.OpenAsync();
        await using var cmd=new NpgsqlCommand("SELECT count(*) FROM analytics.ingestion_change_receipts WHERE event_id=@id AND reconciled_at_utc IS NULL",connection);
        cmd.Parameters.AddWithValue("id",value.EventId);
        Assert.AreEqual(1L,(long)(await cmd.ExecuteScalarAsync())!);
    }
}
