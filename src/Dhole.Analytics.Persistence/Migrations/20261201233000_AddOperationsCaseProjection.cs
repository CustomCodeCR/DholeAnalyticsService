using Dhole.Analytics.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Dhole.Analytics.Persistence.Migrations;

[DbContext(typeof(ServiceDbContext))]
[Migration("20261201233000_AddOperationsCaseProjection")]
public sealed class AddOperationsCaseProjection : Migration
{
    protected override void Up(MigrationBuilder m)
    {
        m.CreateTable(name: "operations_cases_current", schema: "analytics",
            columns: table => new
            {
                company_id = table.Column<Guid>(type: "uuid", nullable: false),
                case_id = table.Column<Guid>(type: "uuid", nullable: false),
                aggregate_version = table.Column<long>(type: "bigint", nullable: false),
                idtra = table.Column<string>(type: "character varying(100)", nullable: false, maxLength: 100),
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                source_quote_id = table.Column<Guid>(type: "uuid", nullable: true),
                source_quote_option_id = table.Column<Guid>(type: "uuid", nullable: true),
                modality_code = table.Column<string>(type: "character varying(64)", nullable: false, maxLength: 64),
                status = table.Column<string>(type: "character varying(64)", nullable: false, maxLength: 64),
                aperture_type = table.Column<string>(type: "character varying(64)", nullable: false, maxLength: 64),
                origin_country_code = table.Column<string>(type: "character varying(16)", nullable: true, maxLength: 16),
                destination_country_code = table.Column<string>(type: "character varying(16)", nullable: true, maxLength: 16),
                created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ingested_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table => table.PrimaryKey("p_k_operations_cases_current", x => new { x.company_id, x.case_id }));
        m.CreateIndex(name: "ix_operations_cases_company_created", schema: "analytics", table: "operations_cases_current", columns: new[] { "company_id", "created_at_utc" });
        m.CreateTable(name: "operations_case_revisions", schema: "analytics",
            columns: table => new
            {
                company_id = table.Column<Guid>(type: "uuid", nullable: false),
                case_id = table.Column<Guid>(type: "uuid", nullable: false),
                aggregate_version = table.Column<long>(type: "bigint", nullable: false),
                idtra = table.Column<string>(type: "character varying(100)", nullable: false, maxLength: 100),
                account_id = table.Column<Guid>(type: "uuid", nullable: false),
                source_quote_id = table.Column<Guid>(type: "uuid", nullable: true),
                source_quote_option_id = table.Column<Guid>(type: "uuid", nullable: true),
                modality_code = table.Column<string>(type: "character varying(64)", nullable: false, maxLength: 64),
                status = table.Column<string>(type: "character varying(64)", nullable: false, maxLength: 64),
                aperture_type = table.Column<string>(type: "character varying(64)", nullable: false, maxLength: 64),
                origin_country_code = table.Column<string>(type: "character varying(16)", nullable: true, maxLength: 16),
                destination_country_code = table.Column<string>(type: "character varying(16)", nullable: true, maxLength: 16),
                created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ingested_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table => table.PrimaryKey("p_k_operations_case_revisions", x => new { x.company_id, x.case_id, x.aggregate_version }));
        m.CreateIndex(name: "ix_operations_revisions_company_updated", schema: "analytics", table: "operations_case_revisions", columns: new[] { "company_id", "updated_at_utc" });
        m.CreateTable(name: "operations_case_receipts", schema: "analytics",
            columns: table => new
            {
                event_id = table.Column<Guid>(type: "uuid", nullable: false),
                company_id = table.Column<Guid>(type: "uuid", nullable: false),
                case_id = table.Column<Guid>(type: "uuid", nullable: false),
                aggregate_version = table.Column<long>(type: "bigint", nullable: false),
                snapshot_hash = table.Column<string>(type: "character varying(64)", nullable: false, maxLength: 64),
                ingested_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            },
            constraints: table => table.PrimaryKey("p_k_operations_case_receipts", x => x.event_id));

    }

    protected override void Down(MigrationBuilder m)
    {
        m.DropTable("operations_case_receipts", "analytics");
        m.DropTable("operations_case_revisions", "analytics");
        m.DropTable("operations_cases_current", "analytics");
    }
}
