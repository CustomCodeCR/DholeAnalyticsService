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
            object? message;
            try
            {
                message=ParseEnvelope(entry,payload);
            }
            catch(Exception ex) when(ex is JsonException or FormatException or KeyNotFoundException or InvalidOperationException)
            {
                await RejectAsync(redisDb,stream,entry,payload,"malformed-envelope",true,ct);
                return;
            }

            // Unknown/future contracts stay pending so a compatible deployment can recover them.
            if(message is null)
            {
                await RejectAsync(redisDb,stream,entry,payload,"unsupported-contract",false,ct);
                return;
            }
            await using var scope=scopes.CreateAsyncScope();
            var outcome=message switch
            {
                OperationsCaseEventV1 value => await scope.ServiceProvider
                    .GetRequiredService<IOperationsCaseProjectionStore>().ApplyAsync(value,ct),
                PricingSaleEventV1 value => await scope.ServiceProvider
                    .GetRequiredService<IPricingSaleProjectionStore>().ApplyAsync(value,ct),
                DirtyRecordEventV1 value => await new DirtyRecordReceiptStore(
                    config["Postgres:ConnectionString"]!).RecordAsync(value,ct)
                    ? ProjectionOutcome.Applied : ProjectionOutcome.Conflict,
                _ => throw new InvalidOperationException("Unexpected parsed contract.")
            };
            if(IsCommitted(outcome)) await redisDb.StreamAcknowledgeAsync(stream,Group,entry.Id);
            else if(outcome==ProjectionOutcome.Invalid)
                await RejectAsync(redisDb,stream,entry,payload,"invalid-projection",true,ct);
            else
                await RejectAsync(redisDb,stream,entry,payload,"identity-conflict",false,ct);
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested) { throw; }
        catch(Exception ex)
        {
            // Infrastructure failures are retryable; never ACK an uncommitted entry.
            logger.LogWarning("Warehouse entry {EntryId} retained pending: {FailureType}",entry.Id,ex.GetType().Name);
        }
    }

    private async Task RejectAsync(IDatabase redisDb,string stream,StreamEntry entry,string payload,string reason,
        bool terminal,CancellationToken ct)
    {
        var recorded=await new WarehouseRejectedEntryStore(config["Postgres:ConnectionString"]!)
            .RecordAsync(stream,entry.Id.ToString(),payload,reason,ct);
        // Only explicitly malformed/invalid known messages are terminal. Evidence is committed before ACK.
        if(recorded && terminal) await redisDb.StreamAcknowledgeAsync(stream,Group,entry.Id);
        logger.LogWarning("Warehouse entry {EntryId}: {Reason}; evidence persisted {Recorded}; terminal {Terminal}",
            entry.Id,reason,recorded,terminal);
    }

    private static object? ParseEnvelope(StreamEntry entry,string payload)
    {
        if(string.IsNullOrWhiteSpace(payload) || payload.Length>65536 ||
            entry.Values.Count(x=>x.Name=="payload_json")!=1) throw new FormatException("Invalid payload.");
        using var document=JsonDocument.Parse(payload);
        var root=document.RootElement;
        if(root.ValueKind!=JsonValueKind.Object) throw new FormatException("Invalid envelope.");
        var names=new HashSet<string>(StringComparer.Ordinal);
        foreach(var property in root.EnumerateObject())
            if(!names.Add(property.Name)) throw new FormatException("Duplicate envelope property.");
        var eventName=root.GetProperty("eventName").GetString();
        var id=root.GetProperty("eventId").GetGuid();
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
        if(root.GetProperty("schemaVersion").GetInt32()!=1) return null;
        if(eventName==OperationsCaseEventV1.ExpectedEventName)
            return root.Deserialize<OperationsCaseEventV1>(JsonOptions);
        if(eventName==PricingSaleEventV1.ExpectedEventName)
            return root.Deserialize<PricingSaleEventV1>(JsonOptions);
        return DirtyRecordEventV1.Parse(root);
    }

    private static bool IsCommitted(ProjectionOutcome outcome) =>
        outcome is ProjectionOutcome.Applied or ProjectionOutcome.Historical or ProjectionOutcome.Duplicate;
}
