using Dhole.Analytics.Contracts.Ingestion;

namespace Dhole.Analytics.Application.Ingestion;

public static class OperationsCaseProjectionRules
{
    private static bool Text(string? value,int max) => !string.IsNullOrWhiteSpace(value) && value.Length <= max && !value.Any(char.IsControl);
    private static bool OptionalText(string? value,int max) => value is null || Text(value,max);
    private static DateTimeOffset PgInstant(DateTimeOffset value) => new(value.UtcTicks - value.UtcTicks % 10, TimeSpan.Zero);
    public static bool IsValid(OperationsCaseEventV1? message)
    {
        if(message?.Snapshot is not { } s) return false;
        return message.EventId != Guid.Empty && message.SourceService == OperationsCaseEventV1.ExpectedSource &&
            message.EventName == OperationsCaseEventV1.ExpectedEventName && message.SchemaVersion == 1 &&
            (message.CorrelationId?.Length ?? 0) <= 100 &&
            s.CompanyId != Guid.Empty && s.CaseId != Guid.Empty && s.AccountId != Guid.Empty &&
            s.SourceQuoteId != Guid.Empty && s.SourceQuoteOptionId != Guid.Empty && s.AggregateVersion > 0 &&
            Text(s.Idtra,100) && Text(s.Status,64) && Text(s.ModalityCode,64) && Text(s.ApertureType,64) &&
            OptionalText(s.OriginCountryCode,16) && OptionalText(s.DestinationCountryCode,16) &&
            s.CreatedAtUtc != default && s.CreatedAtUtc <= s.UpdatedAtUtc &&
            s.UpdatedAtUtc <= message.OccurredAtUtc;
    }

    public static OperationsCaseSnapshotV1 Normalize(OperationsCaseSnapshotV1 s) => s with
    {
        CreatedAtUtc = PgInstant(s.CreatedAtUtc),
        UpdatedAtUtc = PgInstant(s.UpdatedAtUtc)
    };

    public static OperationsCaseEventV1 Normalize(OperationsCaseEventV1 e) =>
        e with { Snapshot = Normalize(e.Snapshot), OccurredAtUtc = PgInstant(e.OccurredAtUtc) };

    public static ProjectionOutcome Decide(OperationsCaseSnapshotV1? current, OperationsCaseSnapshotV1? existingVersion, OperationsCaseSnapshotV1 incoming)
    {
        incoming = Normalize(incoming);
        if(current is not null)
        {
            current = Normalize(current);
            if(current.CompanyId != incoming.CompanyId || current.CaseId != incoming.CaseId ||
                current.CreatedAtUtc != incoming.CreatedAtUtc) return ProjectionOutcome.Conflict;
        }
        if(existingVersion is not null)
            return Normalize(existingVersion) == incoming ? ProjectionOutcome.Duplicate : ProjectionOutcome.Conflict;
        if(current is null || incoming.AggregateVersion > current.AggregateVersion) return ProjectionOutcome.Applied;
        return incoming.AggregateVersion == current.AggregateVersion ? ProjectionOutcome.Conflict : ProjectionOutcome.Historical;
    }
}

public interface IOperationsCaseProjectionStore
{
    // Isolated scope; ACK only Applied, Historical or Duplicate after durable commit.
    Task<ProjectionOutcome> ApplyAsync(OperationsCaseEventV1 message, CancellationToken ct = default);
}
