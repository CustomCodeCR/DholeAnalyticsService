using Dhole.Analytics.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Dhole.Analytics.Persistence.Migrations;

[DbContext(typeof(ServiceDbContext))]
[Migration("20261212150000_AddPricingBackfillDiagnostics")]
public sealed class AddPricingBackfillDiagnostics : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE VIEW analytics.pricing_history_backfill_diagnostics AS
        SELECT coalesce(source.company_id, fact.company_id) AS company_id,
               count(source.sale_id) AS source_revision_count,
               count(fact.sale_id) AS warehouse_revision_count,
               count(*) FILTER (WHERE fact.sale_id IS NULL) AS missing_revision_count,
               count(*) FILTER (WHERE source.sale_id IS NULL) AS unexpected_revision_count,
               count(*) FILTER (WHERE source.sale_id IS NOT NULL AND fact.sale_id IS NOT NULL
                                AND to_jsonb(source) IS DISTINCT FROM to_jsonb(fact)) AS differing_revision_count
        FROM analytics.pricing_sale_revisions AS source
        FULL JOIN analytics.pricing_sale_history_partitioned AS fact
          USING (company_id, sale_id, aggregate_version)
        GROUP BY coalesce(source.company_id, fact.company_id)
        """);

    protected override void Down(MigrationBuilder migration) =>
        migration.Sql("DROP VIEW analytics.pricing_history_backfill_diagnostics");
}
