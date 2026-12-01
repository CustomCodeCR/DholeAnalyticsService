using System.Text.Json;
using CustomCodeFramework.Messaging.Outbox;
using Dhole.Analytics.Application.Dashboards;
using Dhole.Analytics.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql;

namespace Dhole.Analytics.Persistence.Dashboards;

public sealed class DashboardWorkspaceRow
{
    public Guid OwnerId { get; set; }
    public long Revision { get; set; }
    public string DocumentJson { get; set; } = "{}";
    public DateTimeOffset UpdatedAtUtc { get; set; }
}
internal sealed class DashboardWorkspaceConfiguration : IEntityTypeConfiguration<DashboardWorkspaceRow>
{
    public void Configure(EntityTypeBuilder<DashboardWorkspaceRow> b)
    {
        b.ToTable("dashboard_workspaces", "analytics");
        b.HasKey(x => x.OwnerId).HasName("p_k_dashboard_workspaces");
        b.Property(x => x.OwnerId).HasColumnName("owner_id").ValueGeneratedNever();
        b.Property(x => x.Revision).HasColumnName("revision").IsConcurrencyToken();
        b.Property(x => x.DocumentJson).HasColumnName("document_json").HasColumnType("jsonb").IsRequired();
        b.Property(x => x.UpdatedAtUtc).HasColumnName("updated_at_utc");
    }
}
public sealed class DashboardWorkspaceStore(ServiceDbContext db) : IDashboardWorkspaceStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static DashboardWorkspace Decode(DashboardWorkspaceRow row) =>
        new(row.Revision, JsonSerializer.Deserialize<WorkspaceDocument>(row.DocumentJson, JsonOptions)
            ?? throw new InvalidOperationException("Invalid dashboard workspace"));
    public async Task<DashboardWorkspace> ReadAsync(Guid owner, CancellationToken ct)
    {
        var row = await db.DashboardWorkspaces.AsNoTracking().SingleOrDefaultAsync(x => x.OwnerId == owner, ct);
        return row is null ? new(0, new WorkspaceDocument([])) : Decode(row);
    }
    public async Task<DashboardWorkspace?> SaveAsync(Guid owner, long revision, WorkspaceDocument document, CancellationToken ct)
    {
        var row = await db.DashboardWorkspaces.SingleOrDefaultAsync(x => x.OwnerId == owner, ct);
        if ((row?.Revision ?? 0) != revision) return null;
        if (row is null) { row = new DashboardWorkspaceRow { OwnerId = owner }; db.DashboardWorkspaces.Add(row); }
        row.Revision = checked(revision + 1);
        row.DocumentJson = JsonSerializer.Serialize(document, JsonOptions);
        row.UpdatedAtUtc = DateTimeOffset.UtcNow;
        db.DashboardWorkspaceRevisions.Add(new DashboardWorkspaceRevisionRow {OwnerId=owner,Revision=row.Revision,DocumentJson=row.DocumentJson,SavedAtUtc=row.UpdatedAtUtc});
        // Only a minimal invalidation; never publish the layout or source values.
        db.OutboxMessages.Add(new OutboxMessage {
            EventId = Guid.NewGuid(), EventName = "analytics.workspace.changed.v1", EventType = "analytics.workspace.changed.v1",
            SourceService = "DholeAnalyticsService", CreatedAtUtc = row.UpdatedAtUtc.UtcDateTime,
            PayloadJson = JsonSerializer.Serialize(new { revision = row.Revision })
        });
        try { await db.SaveChangesAsync(ct); return Decode(row); }
        catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); return null; }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg && pg.SqlState == PostgresErrorCodes.UniqueViolation && pg.ConstraintName is "p_k_dashboard_workspaces" or "p_k_dashboard_workspace_revisions")
        { db.ChangeTracker.Clear(); return null; }
    }
}
