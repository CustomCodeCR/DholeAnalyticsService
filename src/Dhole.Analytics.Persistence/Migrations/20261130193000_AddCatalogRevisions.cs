using Dhole.Analytics.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Dhole.Analytics.Persistence.Migrations;

[DbContext(typeof(ServiceDbContext))]
[Migration("20261130193000_AddCatalogRevisions")]
public sealed class AddCatalogRevisions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "catalog_revisions", schema: "analytics",
            columns: table => new
            {
                revision = table.Column<long>(type: "bigint", nullable: false),
                created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                document_json = table.Column<string>(type: "jsonb", nullable: false)
            },
            constraints: table => table.PrimaryKey("p_k_catalog_revisions", x => x.revision));
    }
    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable("catalog_revisions", "analytics");
}
