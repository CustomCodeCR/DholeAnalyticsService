using System.Data;
using Dhole.Analytics.Application.Queries;
using Dhole.Analytics.Contracts.Queries;
using Dhole.Analytics.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Dhole.Analytics.Persistence.Queries;

// Not exposed over REST until the origin access adapter and catalog publication gate exist.
public sealed class PricingSalesQueryExecutor(ServiceDbContext db)
{
    public async Task<QueryResult> ExecuteAsync(AnalyticsQuery request, VerifiedPricingAccess access,
        QueryLimits? limits = null, CancellationToken ct = default)
    {
        var plan = PricingSalesQueryPlanner.Build(request, access, limits);
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        var opened = connection.State != ConnectionState.Open;
        if (opened) await connection.OpenAsync(ct);
        try
        {
            await using var command = new NpgsqlCommand(plan.Sql, connection) { CommandTimeout = plan.TimeoutSeconds };
            foreach (var (name, value) in plan.Parameters) command.Parameters.AddWithValue(name, value);
            await using var reader = await command.ExecuteReaderAsync(ct);
            var rows = new List<IReadOnlyList<object?>>();
            while (await reader.ReadAsync(ct))
            {
                var row = new object?[plan.Columns.Count];
                for (var i = 0; i < row.Length; i++) row[i] = await reader.IsDBNullAsync(i, ct) ? null : reader.GetValue(i);
                rows.Add(row);
            }
            return new(plan.Columns, rows);
        }
        finally { if (opened) await connection.CloseAsync(); }
    }
}
