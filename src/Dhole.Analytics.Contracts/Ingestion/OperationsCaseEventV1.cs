namespace Dhole.Analytics.Contracts.Ingestion;

// Proposed owner contract. No opening JSON, contact details, financial values or credentials.
public sealed record OperationsCaseSnapshotV1(
    Guid CompanyId,
    Guid CaseId,
    long AggregateVersion,
    string Idtra,
    Guid AccountId,
    Guid? SourceQuoteId,
    Guid? SourceQuoteOptionId,
    string ModalityCode,
    string Status,
    string ApertureType,
    string? OriginCountryCode,
    string? DestinationCountryCode,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public sealed record OperationsCaseEventV1(
    Guid EventId, string SourceService, string EventName, int SchemaVersion,
    DateTimeOffset OccurredAtUtc, string? CorrelationId, OperationsCaseSnapshotV1 Snapshot)
{
    public const string ExpectedSource = "DholeOperationsService";
    public const string ExpectedEventName = "operations.analytics.case.snapshot.v1";
}
