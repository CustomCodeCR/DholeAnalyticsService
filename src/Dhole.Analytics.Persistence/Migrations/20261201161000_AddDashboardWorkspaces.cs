using Dhole.Analytics.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
namespace Dhole.Analytics.Persistence.Migrations;
[DbContext(typeof(ServiceDbContext))]
[Migration("20261201161000_AddDashboardWorkspaces")]
public sealed class AddDashboardWorkspaces : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.CreateTable(
        name: "dashboard_workspaces", schema: "analytics",
        columns: table => new {
            owner_id = table.Column<Guid>(type: "uuid", nullable: false),
            revision = table.Column<long>(type: "bigint", nullable: false),
            document_json = table.Column<string>(type: "jsonb", nullable: false),
            updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
        }, constraints: table => table.PrimaryKey("p_k_dashboard_workspaces", x => x.owner_id));
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("dashboard_workspaces", "analytics");
}
