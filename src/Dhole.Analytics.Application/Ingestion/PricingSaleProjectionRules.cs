using Dhole.Analytics.Contracts.Ingestion;

namespace Dhole.Analytics.Application.Ingestion;

public enum ProjectionOutcome { Applied, Historical, Duplicate, Conflict, Invalid }
public static class PricingSaleProjectionRules
{
    public static bool IsValid(PricingSaleEventV1? message)
    {
        if (message?.Snapshot is not { } s) return false;
        return message.EventId != Guid.Empty && message.SourceService == PricingSaleEventV1.ExpectedSource &&
            message.EventName == PricingSaleEventV1.ExpectedEventName && message.SchemaVersion == 1 &&
            (message.CorrelationId?.Length ?? 0) <= 100 &&
            s.CompanyId != Guid.Empty && s.SaleId != Guid.Empty && s.AcceptedOptionId != Guid.Empty &&
            s.AggregateVersion > 0 && s.OriginalAcceptedAtUtc != default &&
            s.BusinessUpdatedAtUtc != default && message.OccurredAtUtc != default &&
            s.OriginalAcceptedAtUtc <= s.BusinessUpdatedAtUtc && s.BusinessUpdatedAtUtc <= message.OccurredAtUtc &&
            new[] { s.SaleUsd, s.CostUsd, s.UtilityUsd, s.SaleCrc, s.CostCrc, s.UtilityCrc }.All(IsRepresentableMoney);
    }

    private static bool IsRepresentableMoney(decimal value) =>
        value > -1_000_000_000_000m && value < 1_000_000_000_000m && decimal.Round(value, 6) == value;

    public static PricingSaleSnapshotV1 Normalize(PricingSaleSnapshotV1 s) => s with
    {
        OriginalAcceptedAtUtc = s.OriginalAcceptedAtUtc.ToUniversalTime(),
        BusinessUpdatedAtUtc = s.BusinessUpdatedAtUtc.ToUniversalTime()
    };

    public static ProjectionOutcome Decide(PricingSaleSnapshotV1? current, PricingSaleSnapshotV1? existingVersion,
        PricingSaleSnapshotV1 incoming)
    {
        if (current is not null && (current.CompanyId != incoming.CompanyId || current.SaleId != incoming.SaleId ||
            current.OriginalAcceptedAtUtc != incoming.OriginalAcceptedAtUtc))
            return ProjectionOutcome.Conflict;
        if (existingVersion is not null)
            return Normalize(existingVersion) == Normalize(incoming) ? ProjectionOutcome.Duplicate : ProjectionOutcome.Conflict;
        if (current is null || incoming.AggregateVersion > current.AggregateVersion) return ProjectionOutcome.Applied;
        if (incoming.AggregateVersion == current.AggregateVersion) return ProjectionOutcome.Conflict;
        return ProjectionOutcome.Historical;
    }
}
public interface IPricingSaleProjectionStore
{
    // Consumer invokes in an isolated DI scope. ACK only Applied/Historical/Duplicate after commit.
    Task<ProjectionOutcome> ApplyAsync(PricingSaleEventV1 message, CancellationToken ct = default);
}
