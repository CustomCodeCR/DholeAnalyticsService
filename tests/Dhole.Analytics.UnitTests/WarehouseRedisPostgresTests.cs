using System.Text.Json;
using Dhole.Analytics.Contracts.Ingestion;
using Dhole.Analytics.Persistence.DbContexts;
using Dhole.Analytics.Workers.Ingestion;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Npgsql;
using StackExchange.Redis;

[TestClass]
public sealed class WarehouseRedisPostgresTests
{
    private const string Group="dhole-analytics-warehouse-v1";

    [TestMethod]
    [TestCategory("Postgres")]
    public async Task RedisWorkerRecoversPendingAndAcknowledgesOnlyCommittedOrTerminalEntries()
    {
        var cs=Environment.GetEnvironmentVariable("ANALYTICS_PROJECTION_TEST_DB")
            ?? throw new InvalidOperationException("Postgres test configuration required.");
        var redisConfig=Environment.GetEnvironmentVariable("ANALYTICS_INGESTION_TEST_REDIS")
            ?? throw new InvalidOperationException("Redis test configuration required.");
        await using var migration=new ServiceDbContext(new DbContextOptionsBuilder<ServiceDbContext>().UseNpgsql(cs).Options);
        await migration.Database.MigrateAsync();
        using var redis=await ConnectionMultiplexer.ConnectAsync(redisConfig);
        var db=redis.GetDatabase();
        var stream="analytics-ci-ingestion-"+Guid.NewGuid().ToString("N");
        var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>
        {
            ["Analytics:WarehouseIngestion:Enabled"]="true",
            ["Redis:AnalyticsIngestion:StreamName"]=stream,
            ["Postgres:ConnectionString"]=cs
        }).Build();
        using var provider=new ServiceCollection().BuildServiceProvider();
        using var worker=new WarehouseIngestionWorker(provider.GetRequiredService<IServiceScopeFactory>(),
            config,redis,NullLogger<WarehouseIngestionWorker>.Instance);
        var value=new DirtyRecordEventV1(Guid.NewGuid(),"DholePricingService","pricing.analytics.record.changed.v1",
            1,DateTimeOffset.UtcNow,"rate",Guid.NewGuid(),"updated");
        var json=new JsonSerializerOptions(JsonSerializerDefaults.Web);
        try
        {
            await db.StreamCreateConsumerGroupAsync(stream,Group,"0-0",createStream:true);
            var original=await db.StreamAddAsync(stream,"payload_json",JsonSerializer.Serialize(value,json));
            var abandoned=await db.StreamReadGroupAsync(stream,Group,"abandoned",">",1);
            Assert.AreEqual(1,abandoned.Length);
            // Redis itself marks the entry idle; no one-minute test delay.
            await db.ExecuteAsync("XCLAIM",stream,Group,"abandoned",0,original.ToString(),"IDLE",61000);
            var malformed=await db.StreamAddAsync(stream,"payload_json","{");
            var duplicate=await db.StreamAddAsync(stream,"payload_json",JsonSerializer.Serialize(value,json));
            var conflict=await db.StreamAddAsync(stream,"payload_json",JsonSerializer.Serialize(value with {Action="deleted"},json));
            var unsupported=await db.StreamAddAsync(stream,"payload_json",JsonSerializer.Serialize(
                value with {EventId=Guid.NewGuid(),SchemaVersion=2},json));
            await worker.StartAsync(CancellationToken.None);
            await using var connection=new NpgsqlConnection(cs);
            await connection.OpenAsync();
            await EventuallyAsync(async () =>
            {
                await using var cmd=new NpgsqlCommand("""
SELECT count(*) FROM analytics.ingestion_rejected_entries WHERE stream_name=@stream
""",connection);
                cmd.Parameters.AddWithValue("stream",stream);
                return (long)(await cmd.ExecuteScalarAsync())! == 3L &&
                    (await db.StreamPendingAsync(stream,Group)).PendingMessageCount==2;
            });
            var pending=await db.StreamPendingMessagesAsync(stream,Group,10,RedisValue.Null);
            var pendingIds=pending.Select(x=>x.MessageId.ToString()).ToHashSet(StringComparer.Ordinal);
            Assert.IsTrue(pendingIds.SetEquals(new[]{conflict.ToString(),unsupported.ToString()}));
            Assert.IsFalse(pendingIds.Contains(original.ToString()));
            Assert.IsFalse(pendingIds.Contains(duplicate.ToString()));
            Assert.IsFalse(pendingIds.Contains(malformed.ToString()));
            await using var receipt=new NpgsqlCommand("""
SELECT count(*) FROM analytics.ingestion_change_receipts WHERE event_id=@id
""",connection);
            receipt.Parameters.AddWithValue("id",value.EventId);
            Assert.AreEqual(1L,(long)(await receipt.ExecuteScalarAsync())!);
        }
        finally
        {
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await worker.StopAsync(timeout.Token);
            await db.KeyDeleteAsync(stream);
        }
    }

    private static async Task EventuallyAsync(Func<Task<bool>> condition)
    {
        var deadline=DateTime.UtcNow.AddSeconds(30);
        while(DateTime.UtcNow<deadline)
        {
            if(await condition()) return;
            await Task.Delay(150);
        }
        Assert.Fail("Redis/Postgres ingestion acceptance condition was not reached.");
    }
}
