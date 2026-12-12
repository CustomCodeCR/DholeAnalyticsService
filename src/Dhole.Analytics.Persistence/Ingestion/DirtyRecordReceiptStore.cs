using System.Security.Cryptography;
using System.Text.Json;
using Dhole.Analytics.Contracts.Ingestion;
using Npgsql;

namespace Dhole.Analytics.Persistence.Ingestion;

/// <summary>Durable queue for future owner reconciliation. No business fact is materialized.</summary>
public sealed class DirtyRecordReceiptStore(string connectionString)
{
    public async Task<bool> RecordAsync(DirtyRecordEventV1 value,CancellationToken ct=default)
    {
        if(!DirtyRecordEventV1.IsAllowed(value)) throw new ArgumentException("Invalid change hint.");
        var hash=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
        await using var connection=new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var transaction=await connection.BeginTransactionAsync(ct);
        await using var insert=new NpgsqlCommand("""
INSERT INTO analytics.ingestion_change_receipts
(event_id,source_service,event_name,entity_kind,record_id,action,occurred_at_utc,payload_hash)
VALUES (@id,@source,@name,@kind,@record,@action,@occurred,@hash)
ON CONFLICT (event_id) DO NOTHING
""",connection,transaction);
        insert.Parameters.AddWithValue("id",value.EventId);
        insert.Parameters.AddWithValue("source",value.SourceService);
        insert.Parameters.AddWithValue("name",value.EventName);
        insert.Parameters.AddWithValue("kind",value.EntityKind);
        insert.Parameters.AddWithValue("record",value.RecordId);
        insert.Parameters.AddWithValue("action",value.Action);
        insert.Parameters.AddWithValue("occurred",value.OccurredAtUtc);
        insert.Parameters.AddWithValue("hash",hash);
        await insert.ExecuteNonQueryAsync(ct);
        await using var check=new NpgsqlCommand(
            "SELECT payload_hash FROM analytics.ingestion_change_receipts WHERE event_id=@id",connection,transaction);
        check.Parameters.AddWithValue("id",value.EventId);
        var existing=await check.ExecuteScalarAsync(ct) as string;
        if(!string.Equals(existing,hash,StringComparison.Ordinal)) return false;
        await transaction.CommitAsync(ct);
        return true;
    }
}
