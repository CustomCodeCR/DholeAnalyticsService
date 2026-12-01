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
    public Guid? LiveDashboardId {get;set;}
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
        b.Property(x=>x.LiveDashboardId).HasColumnName("live_dashboard_id");
        b.HasIndex(x=>x.OwnerId).HasDatabaseName("ix_shared_dashboards_owner");
        b.HasIndex(x=>new{x.AudienceKind,x.Audience}).HasDatabaseName("ix_shared_dashboards_audience");
    }
}
public sealed class DashboardLibraryStore(ServiceDbContext db,IDashboardWorkspaceStore workspaces):IDashboardLibrary
{
    private static readonly JsonSerializerOptions JsonOptions=new(JsonSerializerDefaults.Web);
    private static SharedDashboard Decode(SharedDashboardRow row)=>new(row.Id,row.OwnerId,row.AudienceKind,row.Audience,row.PublishedAtUtc,
        JsonSerializer.Deserialize<DashboardLayout>(row.DocumentJson,JsonOptions)??throw new InvalidOperationException("Invalid shared dashboard"),row.LiveDashboardId.HasValue);
    public async Task<IReadOnlyList<WorkspaceRevision>> HistoryAsync(Guid owner,CancellationToken ct)=>await db.DashboardWorkspaceRevisions.AsNoTracking()
        .Where(x=>x.OwnerId==owner).OrderByDescending(x=>x.Revision).Take(100)
        .Select(x=>new WorkspaceRevision(x.Revision,x.SavedAtUtc)).ToListAsync(ct);
    public async Task<DashboardWorkspace?> RevisionAsync(Guid owner,long revision,CancellationToken ct)
    {
        var row=await db.DashboardWorkspaceRevisions.AsNoTracking().SingleOrDefaultAsync(x=>x.OwnerId==owner&&x.Revision==revision,ct);
        return row is null?null:new(row.Revision,JsonSerializer.Deserialize<WorkspaceDocument>(row.DocumentJson,JsonOptions)
            ??throw new InvalidOperationException("Invalid revision"));
    }
    private IQueryable<SharedDashboardRow> Visible(Guid owner,string[] roles,OperationsAudience[]? memberships)
    {
        var id=owner.ToString();
        var teams=(memberships??[]).Where(m=>m.Kind=="team"&&DashboardLibraryPolicy.IsOperationsAudience(m.Kind,m.Key)).Select(m=>m.Key).Distinct().ToArray();
        var departments=(memberships??[]).Where(m=>m.Kind=="department"&&DashboardLibraryPolicy.IsOperationsAudience(m.Kind,m.Key)).Select(m=>m.Key).Distinct().ToArray();
        return db.SharedDashboards.AsNoTracking().Where(x=>x.OwnerId==owner||
            x.AudienceKind=="user"&&x.Audience==id||x.AudienceKind=="role"&&roles.Contains(x.Audience)||
            x.AudienceKind=="team"&&teams.Contains(x.Audience)||x.AudienceKind=="department"&&departments.Contains(x.Audience));
    }
    private static SharedDashboard? Resolve(SharedDashboardRow row,DashboardWorkspaceRow? workspace,Guid viewer)
    {
        var published=Decode(row);
        if(row.LiveDashboardId is not {} dashboardId)return published;
        var dashboard=workspace is null?null:JsonSerializer.Deserialize<WorkspaceDocument>(workspace.DocumentJson,JsonOptions)?.Dashboards.FirstOrDefault(d=>d.Id==dashboardId);
        var current=dashboard is null?null:DashboardLibraryPolicy.LiveTemplate(dashboard);
        if(current is null)return row.OwnerId==viewer?published with {Available=false}:null;
        return published with {Dashboard=current,LayoutRevision=workspace!.Revision};
    }
    public async Task<IReadOnlyList<SharedDashboard>> ListAsync(Guid owner,string[] roles,CancellationToken ct,OperationsAudience[]? memberships=null)
    {
        var rows=await Visible(owner,roles,memberships).OrderByDescending(x=>x.PublishedAtUtc).ThenBy(x=>x.Id).Take(100).ToListAsync(ct);
        var ownerIds=rows.Where(r=>r.LiveDashboardId.HasValue).Select(r=>r.OwnerId).Distinct().ToArray();
        var owners=await db.DashboardWorkspaces.AsNoTracking().Where(x=>ownerIds.Contains(x.OwnerId)).ToDictionaryAsync(x=>x.OwnerId,ct);
        return rows.Select(row=>Resolve(row,owners.GetValueOrDefault(row.OwnerId),owner)).OfType<SharedDashboard>().ToArray();
    }
    public async Task<SharedDashboard?> GetAsync(Guid owner,string[] roles,Guid id,CancellationToken ct,OperationsAudience[]? memberships=null)
    {
        var row=await Visible(owner,roles,memberships).SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(row is null)return null;
        var workspace=row.LiveDashboardId.HasValue?await db.DashboardWorkspaces.AsNoTracking().SingleOrDefaultAsync(x=>x.OwnerId==row.OwnerId,ct):null;
        return Resolve(row,workspace,owner);
    }
    public async Task<SharedDashboard?> PublishAsync(Guid owner,PublishDashboardRequest request,CancellationToken ct)
    {
        var workspace=await workspaces.ReadAsync(owner,ct);
        var dashboard=workspace.Document.Dashboards.FirstOrDefault(x=>x.Id==request.DashboardId);
        if(dashboard is null)return null;
        var template=request.Live?DashboardLibraryPolicy.LiveTemplate(dashboard):DashboardLibraryPolicy.Template(dashboard);
        if(template is null)return null;
        if(await db.SharedDashboards.CountAsync(x=>x.OwnerId==owner,ct)>=100)return null;
        var row=new SharedDashboardRow{Id=Guid.NewGuid(),OwnerId=owner,AudienceKind=request.AudienceKind,Audience=request.Audience,
            DocumentJson=JsonSerializer.Serialize(template,JsonOptions),PublishedAtUtc=DateTimeOffset.UtcNow,LiveDashboardId=request.Live?dashboard.Id:null};
        db.SharedDashboards.Add(row);Invalidate();await db.SaveChangesAsync(ct);return Decode(row) with {LayoutRevision=request.Live?workspace.Revision:null};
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
