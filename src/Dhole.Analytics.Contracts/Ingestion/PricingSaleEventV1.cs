namespace Dhole.Analytics.Contracts.Ingestion;

// Proposed owner-approved V1 contract; not the existing Operations acceptance event.
// Canonical sale id, acceptance date, company and economic values MUST originate in Pricing.
public sealed record PricingSaleSnapshotV1(
    Guid CompanyId, Guid SaleId, Guid AcceptedOptionId, long AggregateVersion,
    DateTimeOffset OriginalAcceptedAtUtc, DateTimeOffset BusinessUpdatedAtUtc,
    bool IsReportableSale, decimal SaleUsd, decimal CostUsd, decimal UtilityUsd,
    decimal SaleCrc, decimal CostCrc, decimal UtilityCrc);

public sealed record PricingSaleEventV1(
    Guid EventId, string SourceService, string EventName, int SchemaVersion,
    DateTimeOffset OccurredAtUtc, string? CorrelationId, PricingSaleSnapshotV1 Snapshot)
{
    public const string ExpectedSource = "DholePricingService";
    public const string ExpectedEventName = "pricing.analytics.sale.snapshot.v1";
}
