using Npgsql;

namespace Dhole.Analytics.Workers.Ingestion;

internal sealed class WarehouseRefreshWorker(IConfiguration configuration, ILogger<WarehouseRefreshWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        var minutes = configuration.GetValue("Analytics:WarehouseRefresh:IntervalMinutes", 15);
        if (minutes == 0) return;
        if (minutes is < 1 or > 1440)
            throw new InvalidOperationException("Warehouse refresh interval must be 0 to 1440 minutes.");

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(minutes));
        do
        {
            try
            {
                await using var connection = new NpgsqlConnection(configuration["Postgres:ConnectionString"]);
                await connection.OpenAsync(cancellationToken);
                await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
                await using var acquire = new NpgsqlCommand("SELECT pg_try_advisory_xact_lock(932405, 1)", connection, transaction);
                if (await acquire.ExecuteScalarAsync(cancellationToken) is true)
                {
                    // Revisions are immutable. Late arrivals are discovered by identity, including older versions.
                    await using var project = new NpgsqlCommand("""
                        INSERT INTO analytics.pricing_sale_history_partitioned
                        SELECT revision.* FROM analytics.pricing_sale_revisions AS revision
                        WHERE NOT EXISTS (
                            SELECT 1 FROM analytics.pricing_sale_history_partitioned AS fact
                            WHERE (fact.company_id, fact.sale_id, fact.aggregate_version) =
                                  (revision.company_id, revision.sale_id, revision.aggregate_version)
                        )
                        ORDER BY revision.company_id, revision.sale_id, revision.aggregate_version
                        LIMIT 10000
                        ON CONFLICT (company_id, sale_id, aggregate_version) DO NOTHING
                        """, connection, transaction);
                    project.CommandTimeout = 600;
                    await project.ExecuteNonQueryAsync(cancellationToken);
                    await using var refresh = new NpgsqlCommand(
                        "REFRESH MATERIALIZED VIEW CONCURRENTLY analytics.warehouse_pricing_sales_monthly",
                        connection, transaction);
                    refresh.CommandTimeout = 600;
                    await refresh.ExecuteNonQueryAsync(cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                }
            }
            catch (NpgsqlException exception) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning("Warehouse refresh failed ({FailureType}). Retrying at next interval.", exception.GetType().Name);
            }
        } while (await timer.WaitForNextTickAsync(cancellationToken));
    }
}
