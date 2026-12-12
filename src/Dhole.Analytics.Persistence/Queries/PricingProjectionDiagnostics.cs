using System.Data;
using Dhole.Analytics.Application;
using Dhole.Analytics.Application.Queries;
using Dhole.Analytics.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Dhole.Analytics.Persistence.Queries;

public sealed record PricingProjectionHealth(Guid CompanyId, long SalesObserved,
    long RevisionsObserved, long SalesWithInternalGaps, decimal UnobservedVersionsWithinRange,
    long ReceiptsObserved, DateTimeOffset? LastIngestedAtUtc);

// Internal only; a trusted source-policy adapter must establish effective report-wide company access.
// No endpoint, raw payloads, commercial values or sale identities are exposed.
public sealed class PricingProjectionDiagnostics(ServiceDbContext db)
{
    public async Task<IReadOnlyList<PricingProjectionHealth>> ReadAsync(
        VerifiedPricingAccess access, CancellationToken ct = default)
    {
        if (!access.SourcePolicyVerified ||
            !AnalyticsAuthorization.HasScope(access.User, "analytics.datasource.query") ||
            !AnalyticsAuthorization.HasScope(access.User, "pricing.rate-request.view-all") ||
            !access.AllowedFields.Contains("company_id", StringComparer.Ordinal) ||
            access.CompanyIds.Count == 0 || access.CompanyIds.Count > 1000 ||
            access.CompanyIds.Any(id => id == Guid.Empty))
            throw new QueryValidationException("query.source.forbidden");

        // Only holes between the minimum and maximum observed version are known.
        // Never assume a stream starts at version 1 or that source versions are contiguous.
        const string sql = """
            WITH companies AS (SELECT unnest(@companies::uuid[]) AS company_id),
            sale_ranges AS (
                SELECT company_id, sale_id, count(*) AS revision_count,
                       max(aggregate_version)::numeric - min(aggregate_version)::numeric
                       + 1 - count(*) AS unobserved
                FROM analytics.pricing_sale_revisions
                WHERE company_id = ANY(@companies)
                GROUP BY company_id, sale_id
            ), history AS (
                SELECT company_id, count(*) AS sales,
                       sum(revision_count)::bigint AS revisions,
                       count(*) FILTER (WHERE unobserved > 0) AS sales_with_gaps,
                       sum(unobserved) AS unobserved
                FROM sale_ranges GROUP BY company_id
            ), receipts AS (
                SELECT company_id, count(*) AS receipt_count, max(ingested_at_utc) AS last_ingested
                FROM analytics.pricing_sale_receipts
                WHERE company_id = ANY(@companies) GROUP BY company_id
            )
            SELECT c.company_id, coalesce(h.sales, 0), coalesce(h.revisions, 0),
                   coalesce(h.sales_with_gaps, 0), coalesce(h.unobserved, 0),
                   coalesce(r.receipt_count, 0), r.last_ingested
            FROM companies c
            LEFT JOIN history h ON h.company_id = c.company_id
            LEFT JOIN receipts r ON r.company_id = c.company_id
            ORDER BY c.company_id
            """;
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        var opened = connection.State != ConnectionState.Open;
        if (opened) await connection.OpenAsync(ct);
        try
        {
            await using var command = new NpgsqlCommand(sql, connection) { CommandTimeout = 15 };
            command.Parameters.AddWithValue("companies", access.CompanyIds.Distinct().ToArray());
            await using var reader = await command.ExecuteReaderAsync(ct);
            var result = new List<PricingProjectionHealth>();
            while (await reader.ReadAsync(ct))
                result.Add(new(reader.GetGuid(0), reader.GetInt64(1), reader.GetInt64(2),
                    reader.GetInt64(3), reader.GetDecimal(4), reader.GetInt64(5),
                    await reader.IsDBNullAsync(6, ct) ? null : reader.GetFieldValue<DateTimeOffset>(6)));
            return result;
        }
        finally { if (opened) await connection.CloseAsync(); }
    }
}
