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

public sealed class OperationsCaseProjectionStore(ServiceDbContext db) : IOperationsCaseProjectionStore
{
    private const string Consumer = "DholeAnalyticsService.OperationsCases.v1";

    public async Task<ProjectionOutcome> ApplyAsync(OperationsCaseEventV1 message, CancellationToken ct = default)
    {
        if(!OperationsCaseProjectionRules.IsValid(message)) return ProjectionOutcome.Invalid;
        message = OperationsCaseProjectionRules.Normalize(message);
        var s = message.Snapshot;
        var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(message)));
        for(var attempt = 0; attempt < 4; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            var receipt = await db.OperationsCaseReceipts.AsNoTracking().SingleOrDefaultAsync(x => x.EventId == message.EventId, ct);
            if(receipt is not null) return receipt.SnapshotHash == hash ? ProjectionOutcome.Duplicate : ProjectionOutcome.Conflict;
            if(await db.InboxMessages.AsNoTracking().AnyAsync(x => x.EventId == message.EventId && x.ConsumerService == Consumer, ct))
                return ProjectionOutcome.Conflict;
            var current = await db.OperationsCasesCurrent.SingleOrDefaultAsync(x => x.CompanyId == s.CompanyId && x.CaseId == s.CaseId,ct);
            var revision = await db.OperationsCaseRevisions.AsNoTracking().SingleOrDefaultAsync(x => x.CompanyId == s.CompanyId &&
                x.CaseId == s.CaseId && x.AggregateVersion == s.AggregateVersion,ct);
            var decision = OperationsCaseProjectionRules.Decide(current?.Snapshot(),revision?.Snapshot(),s);
            if(decision == ProjectionOutcome.Conflict) return decision;
            var now = DateTimeOffset.UtcNow;
            if(decision != ProjectionOutcome.Duplicate)
            {
                var row = new OperationsCaseRevisionRow();
                row.SetSnapshot(s,now);
                db.OperationsCaseRevisions.Add(row);
            }
            if(decision == ProjectionOutcome.Applied)
            {
                if(current is null)
                {
                    current = new OperationsCaseCurrentRow();
                    current.SetSnapshot(s,now);
                    db.OperationsCasesCurrent.Add(current);
                }
                else current.SetSnapshot(s,now);
                // Internal invalidation only: no case details or user-facing SignalR publication.
                db.OutboxMessages.Add(new OutboxMessage
                {
                    EventId = Guid.NewGuid(), EventName = "analytics.projection.invalidated.v1",
                    EventType = "analytics.projection.invalidated.v1", SourceService = "DholeAnalyticsService",
                    PayloadJson = JsonSerializer.Serialize(new { dataset = "operations.cases", companyId = s.CompanyId, aggregateVersion = s.AggregateVersion }),
                    CorrelationId = message.CorrelationId, CreatedAtUtc = now.UtcDateTime
                });
            }
            db.OperationsCaseReceipts.Add(new OperationsCaseReceiptRow
            {
                EventId = message.EventId, CompanyId = s.CompanyId, CaseId = s.CaseId,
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
                // Single SaveChanges transaction covers history, current, receipt, inbox and outbox.
                await db.SaveChangesAsync(ct);
                return decision;
            }
            catch(DbUpdateConcurrencyException) when(attempt < 3) { db.ChangeTracker.Clear(); }
            catch(DbUpdateException ex) when(attempt < 3 && ex.InnerException is PostgresException pg &&
                pg.SqlState == PostgresErrorCodes.UniqueViolation) { db.ChangeTracker.Clear(); }
        }
        throw new InvalidOperationException("Operations projection concurrency retry exhausted.");
    }
}
