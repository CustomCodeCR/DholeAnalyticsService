using System.Data;
using Dhole.Analytics.Application;
using Dhole.Analytics.Application.Queries;
using Dhole.Analytics.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Dhole.Analytics.Persistence.Queries;

// Internal diagnostic only: observed version slots are not proof of source completeness.
public sealed record PricingProjectionHealth(Guid CompanyId, long Sales, long SalesWithUnobservedVersionSlots,
    long UnobservedVersionSlots, DateTimeOffset LastIngestedAtUtc);
public sealed class PricingProjectionDiagnostics(ServiceDbContext db)
{
    public async Task<IReadOnlyList<PricingProjectionHealth>> InspectAsync(VerifiedPricingAccess access, CancellationToken ct=default)
    {
        if (!access.SourcePolicyVerified || !AnalyticsAuthorization.HasScope(access.User,"analytics.datasource.query") ||
            !AnalyticsAuthorization.HasScope(access.User,"pricing.rate-request.view-all") ||
            access.CompanyIds.Count==0 || access.CompanyIds.Any(id=>id==Guid.Empty) ||
            !access.AllowedFields.Contains("company_id",StringComparer.Ordinal))
            throw new QueryValidationException("query.source.forbidden");
        const string sql = """
            WITH per_sale AS (
                SELECT company_id, sale_id, MAX(aggregate_version)-COUNT(*) AS slots,
                       MAX(ingested_at_utc) AS last_ingested
                FROM analytics.pricing_sale_revisions
                WHERE company_id = ANY(@companies)
                GROUP BY company_id, sale_id
            )
            SELECT company_id, COUNT(*), COUNT(*) FILTER (WHERE slots > 0),
                   SUM(slots)::bigint, MAX(last_ingested)
            FROM per_sale GROUP BY company_id ORDER BY company_id
            """;
        var connection=(NpgsqlConnection)db.Database.GetDbConnection();
        var opened=connection.State!=ConnectionState.Open;
        if(opened) await connection.OpenAsync(ct);
        try
        {
            await using var command=new NpgsqlCommand(sql,connection){CommandTimeout=15};
            command.Parameters.AddWithValue("companies",access.CompanyIds.Distinct().ToArray());
            await using var reader=await command.ExecuteReaderAsync(ct);
            var result=new List<PricingProjectionHealth>();
            while(await reader.ReadAsync(ct))
                result.Add(new(reader.GetGuid(0),reader.GetInt64(1),reader.GetInt64(2),reader.GetInt64(3),
                    reader.GetFieldValue<DateTimeOffset>(4)));
            return result;
        }
        finally { if(opened) await connection.CloseAsync(); }
    }
}
