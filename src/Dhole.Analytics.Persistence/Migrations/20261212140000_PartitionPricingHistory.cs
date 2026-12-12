using Dhole.Analytics.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Dhole.Analytics.Persistence.Migrations;

[DbContext(typeof(ServiceDbContext))]
[Migration("20261212140000_PartitionPricingHistory")]
public sealed class PartitionPricingHistory : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE TABLE analytics.pricing_sale_history_partitioned
            (LIKE analytics.pricing_sale_revisions INCLUDING DEFAULTS INCLUDING CONSTRAINTS)
            PARTITION BY HASH (company_id);
        DO $partitions$
        BEGIN
            FOR bucket IN 0..7 LOOP
                EXECUTE format('CREATE TABLE analytics.warehouse_pricing_revision_p%s PARTITION OF
                    analytics.pricing_sale_history_partitioned FOR VALUES WITH (MODULUS 8, REMAINDER %s)',
                    bucket, bucket);
            END LOOP;
        END
        $partitions$;
        ALTER TABLE analytics.pricing_sale_history_partitioned
            ADD PRIMARY KEY (company_id, sale_id, aggregate_version);
        CREATE INDEX ix_warehouse_pricing_revision_effective
            ON analytics.pricing_sale_history_partitioned
            (company_id, sale_id, business_updated_at_utc DESC, aggregate_version DESC);
        """);

    protected override void Down(MigrationBuilder migration) =>
        throw new NotSupportedException("Keep partitioned revision history when rolling back application code.");
}
