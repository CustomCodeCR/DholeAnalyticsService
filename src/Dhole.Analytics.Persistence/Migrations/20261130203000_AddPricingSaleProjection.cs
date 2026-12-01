using Dhole.Analytics.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Dhole.Analytics.Persistence.Migrations;

[DbContext(typeof(ServiceDbContext))]
[Migration("20261130203000_AddPricingSaleProjection")]
public sealed class AddPricingSaleProjection : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(name: "pricing_sales_current", schema: "analytics",
            columns: table => new
            {
                company_id = table.Column<Guid>(type: "uuid", nullable: false),
                sale_id = table.Column<Guid>(type: "uuid", nullable: false),
                aggregate_version = table.Column<long>(type: "bigint", nullable: false),
                accepted_option_id = table.Column<Guid>(type: "uuid", nullable: false),
                original_accepted_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                business_updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                is_reportable_sale = table.Column<bool>(type: "boolean", nullable: false),
                sale_usd = table.Column<decimal>(type: "numeric", nullable: false),
                cost_usd = table.Column<decimal>(type: "numeric", nullable: false),
                utility_usd = table.Column<decimal>(type: "numeric", nullable: false),
                sale_crc = table.Column<decimal>(type: "numeric", nullable: false),
                cost_crc = table.Column<decimal>(type: "numeric", nullable: false),
                utility_crc = table.Column<decimal>(type: "numeric", nullable: false),
                ingested_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table => table.PrimaryKey("p_k_pricing_sales_current", x => new { x.company_id, x.sale_id }));
        migrationBuilder.CreateIndex(name: "i_x_pricing_sales_current_company_id_original_accepted_at_utc", schema: "analytics", table: "pricing_sales_current", columns: new[] { "company_id", "original_accepted_at_utc" });

        migrationBuilder.CreateTable(name: "pricing_sale_revisions", schema: "analytics",
            columns: table => new
            {
                company_id = table.Column<Guid>(type: "uuid", nullable: false),
                sale_id = table.Column<Guid>(type: "uuid", nullable: false),
                aggregate_version = table.Column<long>(type: "bigint", nullable: false),
                accepted_option_id = table.Column<Guid>(type: "uuid", nullable: false),
                original_accepted_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                business_updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                is_reportable_sale = table.Column<bool>(type: "boolean", nullable: false),
                sale_usd = table.Column<decimal>(type: "numeric", nullable: false),
                cost_usd = table.Column<decimal>(type: "numeric", nullable: false),
                utility_usd = table.Column<decimal>(type: "numeric", nullable: false),
                sale_crc = table.Column<decimal>(type: "numeric", nullable: false),
                cost_crc = table.Column<decimal>(type: "numeric", nullable: false),
                utility_crc = table.Column<decimal>(type: "numeric", nullable: false),
                ingested_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table => table.PrimaryKey("p_k_pricing_sale_revisions", x => new { x.company_id, x.sale_id, x.aggregate_version }));

        migrationBuilder.CreateTable(name: "pricing_sale_receipts", schema: "analytics",
            columns: table => new
            {
                event_id = table.Column<Guid>(type: "uuid", nullable: false),
                company_id = table.Column<Guid>(type: "uuid", nullable: false),
                sale_id = table.Column<Guid>(type: "uuid", nullable: false),
                aggregate_version = table.Column<long>(type: "bigint", nullable: false),
                snapshot_hash = table.Column<string>(type: "character varying(64)", nullable: false, maxLength: 64),
                ingested_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table => table.PrimaryKey("p_k_pricing_sale_receipts", x => x.event_id));
    }
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("pricing_sale_receipts", "analytics");
        migrationBuilder.DropTable("pricing_sale_revisions", "analytics");
        migrationBuilder.DropTable("pricing_sales_current", "analytics");
    }
}
