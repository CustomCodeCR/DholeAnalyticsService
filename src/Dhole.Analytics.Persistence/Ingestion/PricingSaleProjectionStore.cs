using System.Security.Cryptography;
using System.Text.Json;
using CustomCodeFramework.Messaging.Inbox;
using CustomCodeFramework.Messaging.Outbox;
using Dhole.Analytics.Application.Ingestion;
using Dhole.Analytics.Contracts.Ingestion;
using Dhole.Analytics.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Dhole.Analytics.Persistence.Ingestion;

public sealed class PricingSaleProjectionStore(ServiceDbContext db) : IPricingSaleProjectionStore
{
    private const string Consumer = "DholeAnalyticsService.PricingSales.v1";

    public async Task<ProjectionOutcome> ApplyAsync(PricingSaleEventV1 message, CancellationToken ct = default)
    {
        if (!PricingSaleProjectionRules.IsValid(message)) return ProjectionOutcome.Invalid;
        var s = PricingSaleProjectionRules.Normalize(message.Snapshot);
        // Stable decimal representation is provided by the typed snapshot; record equality
        // handles numeric scale for duplicate revisions. Receipt hash binds the full envelope.
        var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            message with { Snapshot = s, OccurredAtUtc = message.OccurredAtUtc.ToUniversalTime() })));
        for (var attempt = 0; attempt < 4; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            var receipt = await db.PricingSaleReceipts.AsNoTracking().SingleOrDefaultAsync(x => x.EventId == message.EventId, ct);
            if (receipt is not null)
                return receipt.SnapshotHash == hash ? ProjectionOutcome.Duplicate : ProjectionOutcome.Conflict;

            var current = await db.PricingSalesCurrent.SingleOrDefaultAsync(x => x.CompanyId == s.CompanyId && x.SaleId == s.SaleId, ct);
            var previous = await db.PricingSaleRevisions.AsNoTracking().SingleOrDefaultAsync(
                x => x.CompanyId == s.CompanyId && x.SaleId == s.SaleId && x.AggregateVersion == s.AggregateVersion, ct);
            var decision = PricingSaleProjectionRules.Decide(current?.Snapshot(), previous?.Snapshot(), s);
            if (decision == ProjectionOutcome.Conflict) return decision;
            var now = DateTimeOffset.UtcNow;
            if (decision != ProjectionOutcome.Duplicate)
            {
                var revision = new PricingSaleRevisionRow();
                revision.SetSnapshot(s, now);
                db.PricingSaleRevisions.Add(revision);
            }
            if (decision == ProjectionOutcome.Applied)
            {
                if (current is null)
                {
                    current = new PricingSaleCurrentRow();
                    current.SetSnapshot(s, now);
                    db.PricingSalesCurrent.Add(current);
                }
                else current.SetSnapshot(s, now);
            }
            // A late revision changes business-effective historical results even when
            // the current fact remains unchanged. Invalidate both paths durably.
            if (decision is ProjectionOutcome.Applied or ProjectionOutcome.Historical)
            {
                db.OutboxMessages.Add(new OutboxMessage
                {
                    EventId = Guid.NewGuid(), EventName = "analytics.projection.invalidated.v1",
                    EventType = "analytics.projection.invalidated.v1", SourceService = "DholeAnalyticsService",
                    PayloadJson = JsonSerializer.Serialize(new { dataset = "pricing.sales", companyId = s.CompanyId,
                        aggregateVersion = current!.AggregateVersion, revisionVersion = s.AggregateVersion,
                        historicalOnly = decision == ProjectionOutcome.Historical }), CorrelationId = message.CorrelationId,
                    CreatedAtUtc = now.UtcDateTime
                });
            }
            db.PricingSaleReceipts.Add(new PricingSaleReceiptRow
            {
                EventId = message.EventId, CompanyId = s.CompanyId, SaleId = s.SaleId,
                AggregateVersion = s.AggregateVersion, SnapshotHash = hash, IngestedAtUtc = now
            });
            db.InboxMessages.Add(new InboxMessage
            {
                EventId = message.EventId, EventType = message.EventName, EventName = message.EventName,
                SourceService = message.SourceService, ConsumerService = Consumer, CorrelationId = message.CorrelationId,
                Status = InboxMessageStatus.Processed, CreatedAtUtc = now.UtcDateTime, ProcessedAtUtc = now.UtcDateTime
            });
            try
            {
                // EF uses one transaction: history, latest fact, receipt, inbox and invalidation.
                await db.SaveChangesAsync(ct);
                return decision;
            }
            catch (DbUpdateConcurrencyException) when (attempt < 3) { db.ChangeTracker.Clear(); }
            catch (DbUpdateException ex) when (attempt < 3 && ex.InnerException is PostgresException pg &&
                pg.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                db.ChangeTracker.Clear();
            }
        }
        throw new InvalidOperationException("Projection concurrency retry exhausted.");
    }
}
