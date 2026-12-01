using System.Text.Json;
using CustomCodeFramework.Messaging.Outbox;
using Dhole.Analytics.Application.Catalog;
using Dhole.Analytics.Domain.Catalog;
using Dhole.Analytics.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Dhole.Analytics.Persistence.Catalog;

public sealed class CatalogRevisionRow
{
    public long Revision { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public string CreatedBy { get; set; } = string.Empty;
    public string DocumentJson { get; set; } = "{}";
}

public sealed class CatalogRevisionStore(ServiceDbContext db) : ICatalogRevisionStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static CatalogRevision Decode(CatalogRevisionRow row) => new(
        row.Revision, row.CreatedAtUtc, row.CreatedBy,
        JsonSerializer.Deserialize<CatalogDocument>(row.DocumentJson, JsonOptions)
            ?? throw new InvalidOperationException("Stored catalog document is invalid."));

    public async Task<CatalogRevision?> LatestAsync(CancellationToken ct)
    {
        var row = await db.CatalogRevisions.AsNoTracking().OrderByDescending(r => r.Revision).FirstOrDefaultAsync(ct);
        return row is null ? null : Decode(row);
    }

    public async Task<CatalogRevision?> FindAsync(long revision, CancellationToken ct)
    {
        var row = await db.CatalogRevisions.AsNoTracking().SingleOrDefaultAsync(r => r.Revision == revision, ct);
        return row is null ? null : Decode(row);
    }

    public async Task<CatalogRevision?> AppendDraftAsync(long expectedRevision, string actor, CatalogDocument document, CancellationToken ct)
    {
        var latest = await db.CatalogRevisions.MaxAsync(r => (long?)r.Revision, ct) ?? 0;
        if (latest != expectedRevision) return null;
        var now = DateTimeOffset.UtcNow;
        var row = new CatalogRevisionRow { Revision = checked(expectedRevision + 1), CreatedAtUtc = now,
            CreatedBy = actor, DocumentJson = JsonSerializer.Serialize(document, JsonOptions) };
        db.CatalogRevisions.Add(row);
        // Persist metadata and its minimal invalidation in the SAME SaveChanges transaction.
        // Draft details, users and field definitions are not included in the event.
        var message = new OutboxMessage
        {
            EventId = Guid.NewGuid(), EventName = "analytics.catalog.draft.saved.v1",
            EventType = "analytics.catalog.draft.saved.v1", SourceService = "DholeAnalyticsService",
            PayloadJson = JsonSerializer.Serialize(new { revision = row.Revision, schemaVersion = 1 }),
            CreatedAtUtc = now.UtcDateTime
        };
        db.OutboxMessages.Add(message);
        try
        {
            await db.SaveChangesAsync(ct);
            return Decode(row);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg &&
            pg.SqlState == PostgresErrorCodes.UniqueViolation && pg.ConstraintName == "p_k_catalog_revisions")
        {
            db.Entry(row).State = EntityState.Detached;
            db.Entry(message).State = EntityState.Detached;
            return null;
        }
    }
}
