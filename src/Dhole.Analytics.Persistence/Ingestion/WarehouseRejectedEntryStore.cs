using System.Security.Cryptography;
using System.Text;
using Npgsql;

namespace Dhole.Analytics.Persistence.Ingestion;

/// <summary>Restricted operational evidence only; never stores raw untrusted payloads or grants access.</summary>
public sealed class WarehouseRejectedEntryStore(string connectionString)
{
    public async Task<bool> RecordAsync(string stream,string entryId,string payload,string reason,CancellationToken ct=default)
    {
        if(string.IsNullOrWhiteSpace(stream) || string.IsNullOrWhiteSpace(entryId) ||
            reason is not ("malformed-envelope" or "invalid-projection" or "identity-conflict" or "unsupported-contract"))
            throw new ArgumentException("Invalid rejection metadata.");
        var hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));
        await using var connection=new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var transaction=await connection.BeginTransactionAsync(ct);
        await using var insert=new NpgsqlCommand("""
INSERT INTO analytics.ingestion_rejected_entries (stream_name,entry_id,payload_hash,reason)
VALUES (@stream,@entry,@hash,@reason)
ON CONFLICT (stream_name,entry_id) DO NOTHING
""",connection,transaction);
        insert.Parameters.AddWithValue("stream",stream);
        insert.Parameters.AddWithValue("entry",entryId);
        insert.Parameters.AddWithValue("hash",hash);
        insert.Parameters.AddWithValue("reason",reason);
        await insert.ExecuteNonQueryAsync(ct);
        await using var check=new NpgsqlCommand("""
SELECT EXISTS (SELECT 1 FROM analytics.ingestion_rejected_entries
WHERE stream_name=@stream AND entry_id=@entry AND payload_hash=@hash AND reason=@reason)
""",connection,transaction);
        check.Parameters.AddWithValue("stream",stream);
        check.Parameters.AddWithValue("entry",entryId);
        check.Parameters.AddWithValue("hash",hash);
        check.Parameters.AddWithValue("reason",reason);
        if(await check.ExecuteScalarAsync(ct) is not true) return false;
        await transaction.CommitAsync(ct);
        return true;
    }
}
