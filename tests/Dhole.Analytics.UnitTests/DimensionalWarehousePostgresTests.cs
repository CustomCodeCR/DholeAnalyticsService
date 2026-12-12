using Dhole.Analytics.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Npgsql;

[TestClass]
public sealed class DimensionalWarehousePostgresTests
{
    [TestMethod]
    [TestCategory("Postgres")]
    public async Task WarehousePreservesCompanyGrainAndEffectiveIntervals()
    {
        var connectionString = Environment.GetEnvironmentVariable("ANALYTICS_PROJECTION_TEST_DB")
            ?? throw new InvalidOperationException("Postgres test configuration required.");
        await using var context = new ServiceDbContext(
            new DbContextOptionsBuilder<ServiceDbContext>().UseNpgsql(connectionString).Options);
        await context.Database.MigrateAsync();

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var company = Guid.NewGuid();
        var otherCompany = Guid.NewGuid();
        var entity = Guid.NewGuid();

        await using var seed = new NpgsqlCommand("""
            INSERT INTO analytics.operations_case_revisions
                (company_id, case_id, aggregate_version, idtra, account_id, modality_code, status,
                 aperture_type, created_at_utc, updated_at_utc, ingested_at_utc)
            SELECT v.company_id, @entity, v.version, 'IDTRA12345', @entity, 'FCL', v.status, 'Manual',
                   '2026-01-01 01:00+00', v.effective, now()
            FROM (VALUES
                (@company, 3, 'Closed',   timestamptz '2026-01-03 01:00+00'),
                (@company, 1, 'Open',     timestamptz '2026-01-01 01:00+00'),
                (@company, 2, 'Open',     timestamptz '2026-01-02 01:00+00'),
                (@other,   1, 'InReview', timestamptz '2026-01-01 01:00+00')
            ) AS v(company_id, version, status, effective);

            INSERT INTO analytics.pricing_sales_current
                (company_id, sale_id, aggregate_version, accepted_option_id, original_accepted_at_utc,
                 business_updated_at_utc, is_reportable_sale, sale_usd, cost_usd, utility_usd,
                 sale_crc, cost_crc, utility_crc, ingested_at_utc)
            VALUES
                (@company, @entity, 1, @entity, '2026-01-01 01:00+00', '2026-01-01 01:00+00',
                 true, 100, 80, 20, 50000, 40000, 10000, now()),
                (@other, @entity, 1, @entity, '2026-01-01 01:00+00', '2026-01-01 01:00+00',
                 false, 100, 80, 20, 50000, 40000, 10000, now());

            REFRESH MATERIALIZED VIEW analytics.warehouse_pricing_sales_monthly;
            """, connection, transaction);
        seed.Parameters.AddWithValue("company", company);
        seed.Parameters.AddWithValue("other", otherCompany);
        seed.Parameters.AddWithValue("entity", entity);
        await seed.ExecuteNonQueryAsync();

        await using var verify = new NpgsqlCommand("""
            SELECT count(*)
            FROM analytics.warehouse_operations_case_dimension_history
            WHERE company_id = @company AND case_id = @entity
              AND ((status = 'Open' AND valid_from_utc = '2026-01-01 01:00+00'
                                    AND valid_to_utc = '2026-01-03 01:00+00')
                OR (status = 'Closed' AND valid_from_utc = '2026-01-03 01:00+00' AND valid_to_utc IS NULL));
            SELECT count(*) FROM analytics.warehouse_operations_case_dimension_history
            WHERE company_id = @company AND case_id = @entity;
            SELECT count(*) FROM analytics.warehouse_pricing_sales_monthly AS fact
            JOIN analytics.warehouse_calendar_dimension AS calendar
                ON calendar.business_date = date '2025-12-31' AND calendar.month_start = fact.month_start
            WHERE fact.company_id = @company AND fact.month_start = date '2025-12-01'
                AND fact.sale_count = 1 AND fact.sale_usd = 100 AND fact.sale_crc = 50000;
            SELECT count(*) FROM analytics.warehouse_pricing_sales_monthly WHERE company_id = @other;
            """, connection, transaction);
        verify.Parameters.AddWithValue("company", company);
        verify.Parameters.AddWithValue("other", otherCompany);
        verify.Parameters.AddWithValue("entity", entity);

        await using var reader = await verify.ExecuteReaderAsync();
        foreach (var expected in new long[] { 2, 2, 1, 0 })
        {
            Assert.IsTrue(await reader.ReadAsync());
            Assert.AreEqual(expected, reader.GetInt64(0));
            await reader.NextResultAsync();
        }
    }
}
