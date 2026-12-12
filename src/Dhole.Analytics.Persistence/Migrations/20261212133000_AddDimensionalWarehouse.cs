using Dhole.Analytics.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Dhole.Analytics.Persistence.Migrations;

[DbContext(typeof(ServiceDbContext))]
[Migration("20261212133000_AddDimensionalWarehouse")]
public sealed class AddDimensionalWarehouse : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        CREATE INDEX ix_pricing_revisions_effective
            ON analytics.pricing_sale_revisions
                (company_id, sale_id, business_updated_at_utc DESC, aggregate_version DESC);
        CREATE INDEX ix_operations_revisions_effective
            ON analytics.operations_case_revisions
                (company_id, case_id, updated_at_utc DESC, aggregate_version DESC);

        CREATE VIEW analytics.warehouse_pricing_sale_fact AS
        SELECT company_id, sale_id, aggregate_version, accepted_option_id,
               (original_accepted_at_utc AT TIME ZONE 'America/Costa_Rica')::date AS business_date,
               original_accepted_at_utc, business_updated_at_utc, ingested_at_utc,
               is_reportable_sale, sale_usd, cost_usd, utility_usd, sale_crc, cost_crc, utility_crc
        FROM analytics.pricing_sales_current;

        CREATE VIEW analytics.warehouse_operations_case_fact AS
        SELECT company_id, case_id, aggregate_version, account_id,
               source_quote_id, source_quote_option_id, status, modality_code, aperture_type,
               origin_country_code, destination_country_code,
               (created_at_utc AT TIME ZONE 'America/Costa_Rica')::date AS business_date,
               created_at_utc, updated_at_utc, ingested_at_utc
        FROM analytics.operations_cases_current;

        CREATE VIEW analytics.warehouse_calendar_dimension AS
        WITH dates AS (
            SELECT business_date FROM analytics.warehouse_pricing_sale_fact
            UNION
            SELECT business_date FROM analytics.warehouse_operations_case_fact
        )
        SELECT business_date,
               date_trunc('week', business_date::timestamp)::date AS week_start,
               date_trunc('month', business_date::timestamp)::date AS month_start,
               date_trunc('quarter', business_date::timestamp)::date AS quarter_start,
               extract(year FROM business_date)::integer AS calendar_year,
               extract(isoyear FROM business_date)::integer AS iso_year,
               extract(week FROM business_date)::integer AS iso_week
        FROM dates;

        CREATE VIEW analytics.warehouse_operations_case_dimension_history AS
        WITH effective_versions AS (
            SELECT DISTINCT ON (company_id, case_id, updated_at_utc)
                   company_id, case_id, aggregate_version, account_id, status, modality_code,
                   aperture_type, origin_country_code, destination_country_code,
                   updated_at_utc AS valid_from_utc
            FROM analytics.operations_case_revisions
            ORDER BY company_id, case_id, updated_at_utc, aggregate_version DESC
        ),
        ordered AS (
            SELECT *,
                   lag(aggregate_version) OVER timeline AS previous_version,
                   lag(jsonb_build_array(account_id, status, modality_code, aperture_type,
                           origin_country_code, destination_country_code)) OVER timeline AS previous_attributes
            FROM effective_versions
            WINDOW timeline AS (PARTITION BY company_id, case_id ORDER BY valid_from_utc)
        ),
        changes AS (
            SELECT * FROM ordered
            WHERE previous_version IS NULL OR
                  jsonb_build_array(account_id, status, modality_code, aperture_type,
                      origin_country_code, destination_country_code) IS DISTINCT FROM previous_attributes
        )
        SELECT company_id, case_id, aggregate_version, account_id, status, modality_code,
               aperture_type, origin_country_code, destination_country_code, valid_from_utc,
               lead(valid_from_utc) OVER (PARTITION BY company_id, case_id ORDER BY valid_from_utc) AS valid_to_utc
        FROM changes;

        CREATE MATERIALIZED VIEW analytics.warehouse_pricing_sales_monthly AS
        SELECT company_id, date_trunc('month', business_date::timestamp)::date AS month_start,
               count(*) AS sale_count, sum(sale_usd) AS sale_usd, sum(sale_crc) AS sale_crc,
               max(ingested_at_utc) AS latest_included_ingestion_utc
        FROM analytics.warehouse_pricing_sale_fact
        WHERE is_reportable_sale
        GROUP BY company_id, date_trunc('month', business_date::timestamp)::date;

        CREATE UNIQUE INDEX ix_warehouse_pricing_monthly_company_month
            ON analytics.warehouse_pricing_sales_monthly (company_id, month_start);
        """);

    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        DROP MATERIALIZED VIEW analytics.warehouse_pricing_sales_monthly;
        DROP VIEW analytics.warehouse_operations_case_dimension_history;
        DROP VIEW analytics.warehouse_calendar_dimension;
        DROP VIEW analytics.warehouse_operations_case_fact;
        DROP VIEW analytics.warehouse_pricing_sale_fact;
        DROP INDEX analytics.ix_operations_revisions_effective;
        DROP INDEX analytics.ix_pricing_revisions_effective;
        """);
}
