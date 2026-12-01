using Dhole.Analytics.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
namespace Dhole.Analytics.Persistence.Migrations;
[DbContext(typeof(ServiceDbContext))]
[Migration("20261201173000_AddDashboardLibrary")]
public sealed class AddDashboardLibrary:Migration
{
    protected override void Up(MigrationBuilder m)
    {
        m.CreateTable(name:"dashboard_workspace_revisions",schema:"analytics",columns:t=>new{
            owner_id=t.Column<Guid>(type:"uuid",nullable:false),revision=t.Column<long>(type:"bigint",nullable:false),
            document_json=t.Column<string>(type:"jsonb",nullable:false),saved_at_utc=t.Column<DateTimeOffset>(type:"timestamp with time zone",nullable:false)
        },constraints:t=>t.PrimaryKey("p_k_dashboard_workspace_revisions",x=>new{x.owner_id,x.revision}));
        m.Sql("INSERT INTO analytics.dashboard_workspace_revisions (owner_id,revision,document_json,saved_at_utc) SELECT owner_id,revision,document_json,updated_at_utc FROM analytics.dashboard_workspaces");
        m.CreateTable(name:"shared_dashboards",schema:"analytics",columns:t=>new{
            id=t.Column<Guid>(type:"uuid",nullable:false),owner_id=t.Column<Guid>(type:"uuid",nullable:false),
            audience_kind=t.Column<string>(type:"character varying(16)",maxLength:16,nullable:false),
            audience=t.Column<string>(type:"character varying(120)",maxLength:120,nullable:false),
            document_json=t.Column<string>(type:"jsonb",nullable:false),published_at_utc=t.Column<DateTimeOffset>(type:"timestamp with time zone",nullable:false)
        },constraints:t=>t.PrimaryKey("p_k_shared_dashboards",x=>x.id));
        m.CreateIndex("ix_shared_dashboards_owner","shared_dashboards","owner_id",schema:"analytics");
        m.CreateIndex("ix_shared_dashboards_audience","shared_dashboards",new[]{"audience_kind","audience"},schema:"analytics");
    }
    protected override void Down(MigrationBuilder m){m.DropTable("shared_dashboards","analytics");m.DropTable("dashboard_workspace_revisions","analytics");}
}
