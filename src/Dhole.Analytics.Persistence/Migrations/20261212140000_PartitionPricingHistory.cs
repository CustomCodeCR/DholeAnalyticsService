using Dhole.Analytics.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Dhole.Analytics.Persistence.Migrations;

[DbContext(typeof(ServiceDbContext))]
[Migration("20261212140000_PartitionPricingHistory")]
public sealed class PartitionPricingHistory : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        SET LOCAL lock_timeout = '5s';
        LOCK TABLE analytics.pricing_sale_revisions IN ACCESS EXCLUSIVE MODE;
        DO $guard$
        BEGIN
            IF EXISTS (
                SELECT 1 FROM pg_class
                WHERE oid = 'analytics.pricing_sale_revisions'::regclass
                  AND (relacl IS NOT NULL OR relrowsecurity OR relforcerowsecurity
                       OR relowner <> current_user::regrole)
            ) OR EXISTS (
                SELECT 1 FROM pg_trigger
                WHERE tgrelid = 'analytics.pricing_sale_revisions'::regclass
            ) THEN
                RAISE EXCEPTION 'Review deployment-specific permissions or triggers before partitioning';
            END IF;
        END
        $guard$;
        CREATE TABLE analytics.pricing_sale_history_partitioned
            (LIKE analytics.pricing_sale_revisions INCLUDING DEFAULTS INCLUDING CONSTRAINTS)
            PARTITION BY HASH (company_id);
        DO $partitions$
        BEGIN
            FOR bucket IN 0..7 LOOP
                EXECUTE format('CREATE TABLE analytics.pricing_sale_revisions_p%s PARTITION OF
                    analytics.pricing_sale_history_partitioned FOR VALUES WITH (MODULUS 8, REMAINDER %s)',
                    bucket, bucket);
            END LOOP;
        END
        $partitions$;
        INSERT INTO analytics.pricing_sale_history_partitioned SELECT * FROM analytics.pricing_sale_revisions;
        DROP TABLE analytics.pricing_sale_revisions RESTRICT;
        ALTER TABLE analytics.pricing_sale_history_partitioned RENAME TO pricing_sale_revisions;
        ALTER TABLE analytics.pricing_sale_revisions ADD CONSTRAINT p_k_pricing_sale_revisions
            PRIMARY KEY (company_id, sale_id, aggregate_version);
        CREATE INDEX ix_pricing_revisions_effective ON analytics.pricing_sale_revisions
            (company_id, sale_id, business_updated_at_utc DESC, aggregate_version DESC);
        ANALYZE analytics.pricing_sale_revisions;
        """);

    protected override void Down(MigrationBuilder migration) =>
        throw new NotSupportedException("Keep partitioned revision history when rolling back application code.");
}
