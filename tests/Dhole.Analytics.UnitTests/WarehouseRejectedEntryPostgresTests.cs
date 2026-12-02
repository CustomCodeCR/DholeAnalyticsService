using Dhole.Analytics.Persistence.DbContexts;
using Dhole.Analytics.Persistence.Ingestion;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Npgsql;

[TestClass]
public sealed class WarehouseRejectedEntryPostgresTests
{
    [TestMethod]
    [TestCategory("Postgres")]
    public async Task EvidenceIsDurableIdempotentAndDoesNotStoreRawPayload()
    {
        var cs=Environment.GetEnvironmentVariable("ANALYTICS_PROJECTION_TEST_DB")
            ?? throw new InvalidOperationException("Postgres test configuration required.");
        await using var db=new ServiceDbContext(new DbContextOptionsBuilder<ServiceDbContext>().UseNpgsql(cs).Options);
        await db.Database.MigrateAsync();
        var stream="test-"+Guid.NewGuid().ToString("N");
        const string entry="123-0";
        const string payload="malformed synthetic test data";
        var store=new WarehouseRejectedEntryStore(cs);
        Assert.IsTrue(await store.RecordAsync(stream,entry,payload,"malformed-envelope"));
        Assert.IsTrue(await new WarehouseRejectedEntryStore(cs).RecordAsync(stream,entry,payload,"malformed-envelope"));
        Assert.IsFalse(await store.RecordAsync(stream,entry,"different","malformed-envelope"));
        Assert.IsFalse(await store.RecordAsync(stream,entry,payload,"identity-conflict"));
        await using var connection=new NpgsqlConnection(cs);
        await connection.OpenAsync();
        await using var cmd=new NpgsqlCommand("""
SELECT count(*) FROM analytics.ingestion_rejected_entries
WHERE stream_name=@stream AND entry_id=@entry AND length(payload_hash)=64 AND payload_hash<>@payload
""",connection);
        cmd.Parameters.AddWithValue("stream",stream);
        cmd.Parameters.AddWithValue("entry",entry);
        cmd.Parameters.AddWithValue("payload",payload);
        Assert.AreEqual(1L,(long)(await cmd.ExecuteScalarAsync())!);
    }
}
