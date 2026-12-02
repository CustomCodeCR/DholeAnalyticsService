using Dhole.Analytics.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
namespace Dhole.Analytics.Persistence.Migrations;
[DbContext(typeof(ServiceDbContext))]
[Migration("20261201191000_AddLiveDashboardGrant")]
public sealed class AddLiveDashboardGrant:Migration
{
    protected override void Up(MigrationBuilder m)=>m.AddColumn<Guid>(name:"live_dashboard_id",schema:"analytics",table:"shared_dashboards",type:"uuid",nullable:true);
    protected override void Down(MigrationBuilder m)=>m.DropColumn(name:"live_dashboard_id",schema:"analytics",table:"shared_dashboards");
}
