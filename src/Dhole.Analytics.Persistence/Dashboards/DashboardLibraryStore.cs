using System.Text.Json;
using CustomCodeFramework.Messaging.Outbox;
using Dhole.Analytics.Application.Dashboards;
using Dhole.Analytics.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
namespace Dhole.Analytics.Persistence.Dashboards;

public sealed class DashboardWorkspaceRevisionRow
{
    public Guid OwnerId {get;set;}
    public long Revision {get;set;}
    public string DocumentJson {get;set;}="{}";
    public DateTimeOffset SavedAtUtc {get;set;}
}
public sealed class SharedDashboardRow
{
    public Guid Id {get;set;}
    public Guid OwnerId {get;set;}
    public string AudienceKind {get;set;}="";
    public string Audience {get;set;}="";
    public string DocumentJson {get;set;}="{}";
    public DateTimeOffset PublishedAtUtc {get;set;}
}
internal sealed class DashboardWorkspaceRevisionConfiguration:IEntityTypeConfiguration<DashboardWorkspaceRevisionRow>
{
    public void Configure(EntityTypeBuilder<DashboardWorkspaceRevisionRow> b)
    {
        b.ToTable("dashboard_workspace_revisions","analytics");
        b.HasKey(x=>new{x.OwnerId,x.Revision}).HasName("p_k_dashboard_workspace_revisions");
        b.Property(x=>x.OwnerId).HasColumnName("owner_id");
        b.Property(x=>x.Revision).HasColumnName("revision");
        b.Property(x=>x.DocumentJson).HasColumnName("document_json").HasColumnType("jsonb").IsRequired();
        b.Property(x=>x.SavedAtUtc).HasColumnName("saved_at_utc");
    }
}
internal sealed class SharedDashboardConfiguration:IEntityTypeConfiguration<SharedDashboardRow>
{
    public void Configure(EntityTypeBuilder<SharedDashboardRow> b)
    {
        b.ToTable("shared_dashboards","analytics");
        b.HasKey(x=>x.Id).HasName("p_k_shared_dashboards");
        b.Property(x=>x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x=>x.OwnerId).HasColumnName("owner_id");
        b.Property(x=>x.AudienceKind).HasColumnName("audience_kind").HasMaxLength(16).IsRequired();
        b.Property(x=>x.Audience).HasColumnName("audience").HasMaxLength(120).IsRequired();
        b.Property(x=>x.DocumentJson).HasColumnName("document_json").HasColumnType("jsonb").IsRequired();
        b.Property(x=>x.PublishedAtUtc).HasColumnName("published_at_utc");
        b.HasIndex(x=>x.OwnerId).HasDatabaseName("ix_shared_dashboards_owner");
        b.HasIndex(x=>new{x.AudienceKind,x.Audience}).HasDatabaseName("ix_shared_dashboards_audience");
    }
}
public sealed class DashboardLibraryStore(ServiceDbContext db,IDashboardWorkspaceStore workspaces):IDashboardLibrary
{
    private static readonly JsonSerializerOptions JsonOptions=new(JsonSerializerDefaults.Web);
    private static SharedDashboard Decode(SharedDashboardRow row)=>new(row.Id,row.OwnerId,row.AudienceKind,row.Audience,row.PublishedAtUtc,
        JsonSerializer.Deserialize<DashboardLayout>(row.DocumentJson,JsonOptions)??throw new InvalidOperationException("Invalid shared dashboard"));
    public async Task<IReadOnlyList<WorkspaceRevision>> HistoryAsync(Guid owner,CancellationToken ct)=>await db.DashboardWorkspaceRevisions.AsNoTracking()
        .Where(x=>x.OwnerId==owner).OrderByDescending(x=>x.Revision).Take(100)
        .Select(x=>new WorkspaceRevision(x.Revision,x.SavedAtUtc)).ToListAsync(ct);
    public async Task<DashboardWorkspace?> RevisionAsync(Guid owner,long revision,CancellationToken ct)
    {
        var row=await db.DashboardWorkspaceRevisions.AsNoTracking().SingleOrDefaultAsync(x=>x.OwnerId==owner&&x.Revision==revision,ct);
        return row is null?null:new(row.Revision,JsonSerializer.Deserialize<WorkspaceDocument>(row.DocumentJson,JsonOptions)
            ??throw new InvalidOperationException("Invalid revision"));
    }
    public async Task<IReadOnlyList<SharedDashboard>> ListAsync(Guid owner,string[] roles,CancellationToken ct)
    {
        var id=owner.ToString();
        var rows=await db.SharedDashboards.AsNoTracking().Where(x=>x.OwnerId==owner||
            x.AudienceKind=="user"&&x.Audience==id||x.AudienceKind=="role"&&roles.Contains(x.Audience))
            .OrderByDescending(x=>x.PublishedAtUtc).ThenBy(x=>x.Id).Take(100).ToListAsync(ct);
        return rows.Select(Decode).ToArray();
    }
    public async Task<SharedDashboard?> PublishAsync(Guid owner,PublishDashboardRequest request,CancellationToken ct)
    {
        var workspace=await workspaces.ReadAsync(owner,ct);
        var dashboard=workspace.Document.Dashboards.FirstOrDefault(x=>x.Id==request.DashboardId);
        if(dashboard is null||DashboardLibraryPolicy.Template(dashboard) is not {} template)return null;
        if(await db.SharedDashboards.CountAsync(x=>x.OwnerId==owner,ct)>=100)return null;
        var row=new SharedDashboardRow{Id=Guid.NewGuid(),OwnerId=owner,AudienceKind=request.AudienceKind,Audience=request.Audience,
            DocumentJson=JsonSerializer.Serialize(template,JsonOptions),PublishedAtUtc=DateTimeOffset.UtcNow};
        db.SharedDashboards.Add(row);Invalidate();await db.SaveChangesAsync(ct);return Decode(row);
    }
    public async Task<bool> RevokeAsync(Guid owner,Guid id,CancellationToken ct)
    {
        var row=await db.SharedDashboards.SingleOrDefaultAsync(x=>x.Id==id&&x.OwnerId==owner,ct);
        if(row is null)return false;
        db.SharedDashboards.Remove(row);Invalidate();
        try{await db.SaveChangesAsync(ct);return true;}catch(DbUpdateConcurrencyException){return false;}
    }
    private void Invalidate()=>db.OutboxMessages.Add(new OutboxMessage {
        EventId=Guid.NewGuid(),EventName="analytics.library.changed.v1",EventType="analytics.library.changed.v1",
        SourceService="DholeAnalyticsService",CreatedAtUtc=DateTime.UtcNow,PayloadJson="{}"});
}
