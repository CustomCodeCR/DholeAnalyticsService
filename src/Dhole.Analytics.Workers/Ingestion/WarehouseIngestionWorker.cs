using System.Text.Json;
using Dhole.Analytics.Application.Ingestion;
using Dhole.Analytics.Contracts.Ingestion;
using Dhole.Analytics.Persistence.Ingestion;
using StackExchange.Redis;

namespace Dhole.Analytics.Workers.Ingestion;

internal sealed class WarehouseIngestionWorker(
    IServiceScopeFactory scopes,IConfiguration config,IConnectionMultiplexer redis,
    ILogger<WarehouseIngestionWorker> logger) : BackgroundService
{
    private static readonly JsonSerializerOptions JsonOptions=new(JsonSerializerDefaults.Web);
    private readonly string consumer=Environment.MachineName+"-"+Guid.NewGuid().ToString("N");
    private const string Group="dhole-analytics-warehouse-v1";

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if(!config.GetValue("Analytics:WarehouseIngestion:Enabled",false)) return;
        var stream=config["Redis:AnalyticsIngestion:StreamName"] ?? "dhole.analytics.ingestion.events";
        if(string.IsNullOrWhiteSpace(stream) || stream=="dhole.analytics.events" ||
            stream==config["Redis:Streams:DefaultStreamName"] || stream==config["Redis:Streams:Consumer:StreamName"])
            throw new InvalidOperationException("Warehouse ingestion must use an isolated stream.");
        var db=redis.GetDatabase();
        RedisValue cursor="0-0";
        while(!ct.IsCancellationRequested)
        {
            try
            {
                try { await db.StreamCreateConsumerGroupAsync(stream,Group,"0-0",createStream:true); }
                catch(RedisServerException ex) when(ex.Message.Contains("BUSYGROUP",StringComparison.Ordinal)) { }
                var claimed=await db.StreamAutoClaimAsync(stream,Group,consumer,60000,cursor,count:25);
                cursor=claimed.NextStartId;
                foreach(var entry in claimed.ClaimedEntries) await HandleAsync(db,stream,entry,ct);
                foreach(var entry in await db.StreamReadGroupAsync(stream,Group,consumer,">",25))
                    await HandleAsync(db,stream,entry,ct);
            }
            catch(OperationCanceledException) when(ct.IsCancellationRequested) { break; }
            catch(Exception ex) { logger.LogWarning("Analytics ingestion retry: {FailureType}",ex.GetType().Name); }
            await Task.Delay(TimeSpan.FromSeconds(2),ct);
        }
    }

    private async Task HandleAsync(IDatabase redisDb,string stream,StreamEntry entry,CancellationToken ct)
    {
        try
        {
            ct.ThrowIfCancellationRequested();
            var payload=entry.Values.FirstOrDefault(x=>x.Name=="payload_json").Value.ToString();
            if(string.IsNullOrWhiteSpace(payload) || payload.Length>65536) throw new FormatException("Invalid payload size.");
            using var document=JsonDocument.Parse(payload);
            var root=document.RootElement;
            var eventName=root.GetProperty("eventName").GetString();
            var id=root.GetProperty("eventId").GetGuid();
            // Accept both existing framework and CRM wire field names, reject conflicting identity.
            foreach(var field in entry.Values)
            {
                if(field.Name=="event_id" || field.Name=="header:event_id")
                {
                    if(!Guid.TryParse(field.Value.ToString(),out var headerId) || headerId!=id)
                        throw new FormatException("Event identity mismatch.");
                }
                if(field.Name=="event_type" || field.Name=="message_type")
                    if(field.Value.ToString()!=eventName) throw new FormatException("Event type mismatch.");
                if(field.Name=="header:source_service" &&
                    field.Value.ToString()!=root.GetProperty("sourceService").GetString())
                    throw new FormatException("Source mismatch.");
            }
            await using var scope=scopes.CreateAsyncScope();
            bool accepted;
            if(eventName==OperationsCaseEventV1.ExpectedEventName)
            {
                var value=root.Deserialize<OperationsCaseEventV1>(JsonOptions);
                accepted=value is not null && IsCommitted(await scope.ServiceProvider
                    .GetRequiredService<IOperationsCaseProjectionStore>().ApplyAsync(value,ct));
            }
            else if(eventName==PricingSaleEventV1.ExpectedEventName)
            {
                var value=root.Deserialize<PricingSaleEventV1>(JsonOptions);
                accepted=value is not null && IsCommitted(await scope.ServiceProvider
                    .GetRequiredService<IPricingSaleProjectionStore>().ApplyAsync(value,ct));
            }
            else
            {
                var value=DirtyRecordEventV1.Parse(root);
                accepted=value is not null && await new DirtyRecordReceiptStore(
                    config["Postgres:ConnectionString"]!).RecordAsync(value,ct);
            }
            if(accepted) await redisDb.StreamAcknowledgeAsync(stream,Group,entry.Id);
            else logger.LogWarning("Warehouse entry {EntryId} rejected; retained pending for operator review",entry.Id);
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested) { throw; }
        catch(Exception ex)
        {
            // No payloads in logs; failed/unknown events remain pending, not silently discarded.
            logger.LogWarning("Warehouse entry {EntryId} retained pending: {FailureType}",entry.Id,ex.GetType().Name);
        }
    }

    private static bool IsCommitted(ProjectionOutcome outcome) =>
        outcome is ProjectionOutcome.Applied or ProjectionOutcome.Historical or ProjectionOutcome.Duplicate;
}
