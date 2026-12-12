using Npgsql;

namespace Dhole.Analytics.Persistence.Ingestion;

public sealed record ReconciliationLease(Guid EventId,string SourceService,string EntityKind,Guid RecordId,
    string Action,Guid Token,int Attempt);

/// <summary>Internal work queue only. A hint does not authorize an owner read or a fact publication.</summary>
public sealed class ReconciliationLeaseStore(string connectionString)
{
    public async Task<IReadOnlyList<ReconciliationLease>> ClaimAsync(string source,int limit,
        int leaseSeconds,CancellationToken ct=default)
    {
        if(string.IsNullOrWhiteSpace(source) || limit is < 1 or > 100 || leaseSeconds is < 10 or > 600)
            throw new ArgumentOutOfRangeException(nameof(limit));
        var token=Guid.NewGuid();
        await using var connection=new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var command=new NpgsqlCommand("""
WITH due AS (
    SELECT event_id FROM analytics.ingestion_change_receipts
    WHERE source_service=@source AND reconciled_at_utc IS NULL
      AND next_attempt_at_utc<=now() AND (lease_expires_at_utc IS NULL OR lease_expires_at_utc<=now())
    ORDER BY next_attempt_at_utc,received_at_utc,event_id
    LIMIT @limit FOR UPDATE SKIP LOCKED
)
UPDATE analytics.ingestion_change_receipts r
SET lease_token=@token,lease_expires_at_utc=now()+@seconds*interval '1 second',
    attempt_count=LEAST(r.attempt_count::bigint+1,2147483647)::integer
FROM due WHERE r.event_id=due.event_id
RETURNING r.event_id,r.source_service,r.entity_kind,r.record_id,r.action,r.attempt_count
""",connection);
        command.Parameters.AddWithValue("source",source);
        command.Parameters.AddWithValue("limit",limit);
        command.Parameters.AddWithValue("token",token);
        command.Parameters.AddWithValue("seconds",leaseSeconds);
        var result=new List<ReconciliationLease>();
        await using var reader=await command.ExecuteReaderAsync(ct);
        while(await reader.ReadAsync(ct))
            result.Add(new(reader.GetGuid(0),reader.GetString(1),reader.GetString(2),reader.GetGuid(3),
                reader.GetString(4),token,reader.GetInt32(5)));
        return result;
    }

    // No completion method until the owner-authorized fact and receipt can commit atomically.
    // Failure releases only the current unexpired lease, with bounded exponential backoff.
    public async Task<bool> RetryAsync(ReconciliationLease lease,CancellationToken ct=default)
    {
        var seconds=Math.Min(3600,5*(1<<Math.Clamp(lease.Attempt-1,0,10)));
        await using var connection=new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var command=new NpgsqlCommand("""
UPDATE analytics.ingestion_change_receipts
SET lease_token=NULL,lease_expires_at_utc=NULL,next_attempt_at_utc=now()+@seconds*interval '1 second'
WHERE event_id=@id AND lease_token=@token AND lease_expires_at_utc>now()
  AND reconciled_at_utc IS NULL
""",connection);
        command.Parameters.AddWithValue("id",lease.EventId);
        command.Parameters.AddWithValue("token",lease.Token);
        command.Parameters.AddWithValue("seconds",seconds);
        return await command.ExecuteNonQueryAsync(ct)==1;
    }
}
