using Dhole.Analytics.Contracts.Ingestion;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dhole.Analytics.Persistence.Ingestion;

public sealed class PricingSaleCurrentRow
{
    public Guid CompanyId { get; set; }
    public Guid SaleId { get; set; }
    public long AggregateVersion { get; set; }
    public Guid AcceptedOptionId { get; set; }
    public DateTimeOffset OriginalAcceptedAtUtc { get; set; }
    public DateTimeOffset BusinessUpdatedAtUtc { get; set; }
    public bool IsReportableSale { get; set; }
    public decimal SaleUsd { get; set; }
    public decimal CostUsd { get; set; }
    public decimal UtilityUsd { get; set; }
    public decimal SaleCrc { get; set; }
    public decimal CostCrc { get; set; }
    public decimal UtilityCrc { get; set; }
    public DateTimeOffset IngestedAtUtc { get; set; }
    public PricingSaleSnapshotV1 Snapshot() => new(CompanyId, SaleId, AcceptedOptionId, AggregateVersion, OriginalAcceptedAtUtc, BusinessUpdatedAtUtc, IsReportableSale, SaleUsd, CostUsd, UtilityUsd, SaleCrc, CostCrc, UtilityCrc);
    public void SetSnapshot(PricingSaleSnapshotV1 s, DateTimeOffset ingestedAtUtc)
    {
        CompanyId = s.CompanyId;
        SaleId = s.SaleId;
        AggregateVersion = s.AggregateVersion;
        AcceptedOptionId = s.AcceptedOptionId;
        OriginalAcceptedAtUtc = s.OriginalAcceptedAtUtc;
        BusinessUpdatedAtUtc = s.BusinessUpdatedAtUtc;
        IsReportableSale = s.IsReportableSale;
        SaleUsd = s.SaleUsd;
        CostUsd = s.CostUsd;
        UtilityUsd = s.UtilityUsd;
        SaleCrc = s.SaleCrc;
        CostCrc = s.CostCrc;
        UtilityCrc = s.UtilityCrc;
        IngestedAtUtc = ingestedAtUtc;
    }
}

internal sealed class PricingSaleCurrentRowConfiguration : IEntityTypeConfiguration<PricingSaleCurrentRow>
{
    public void Configure(EntityTypeBuilder<PricingSaleCurrentRow> b)
    {
        b.ToTable("pricing_sales_current", "analytics");
        b.HasKey(x => new { x.CompanyId, x.SaleId }).HasName("p_k_pricing_sales_current");
        b.Property(x => x.CompanyId).HasColumnName("company_id").HasColumnType("uuid").ValueGeneratedNever();
        b.Property(x => x.SaleId).HasColumnName("sale_id").HasColumnType("uuid").ValueGeneratedNever();
        b.Property(x => x.AggregateVersion).HasColumnName("aggregate_version").HasColumnType("bigint").IsConcurrencyToken();
        b.Property(x => x.AcceptedOptionId).HasColumnName("accepted_option_id").HasColumnType("uuid");
        b.Property(x => x.OriginalAcceptedAtUtc).HasColumnName("original_accepted_at_utc").HasColumnType("timestamp with time zone");
        b.Property(x => x.BusinessUpdatedAtUtc).HasColumnName("business_updated_at_utc").HasColumnType("timestamp with time zone");
        b.Property(x => x.IsReportableSale).HasColumnName("is_reportable_sale").HasColumnType("boolean");
        b.Property(x => x.SaleUsd).HasColumnName("sale_usd").HasPrecision(18, 6).HasColumnType("numeric(18,6)");
        b.Property(x => x.CostUsd).HasColumnName("cost_usd").HasPrecision(18, 6).HasColumnType("numeric(18,6)");
        b.Property(x => x.UtilityUsd).HasColumnName("utility_usd").HasPrecision(18, 6).HasColumnType("numeric(18,6)");
        b.Property(x => x.SaleCrc).HasColumnName("sale_crc").HasPrecision(18, 6).HasColumnType("numeric(18,6)");
        b.Property(x => x.CostCrc).HasColumnName("cost_crc").HasPrecision(18, 6).HasColumnType("numeric(18,6)");
        b.Property(x => x.UtilityCrc).HasColumnName("utility_crc").HasPrecision(18, 6).HasColumnType("numeric(18,6)");
        b.Property(x => x.IngestedAtUtc).HasColumnName("ingested_at_utc").HasColumnType("timestamp with time zone");
        b.HasIndex(x => new { x.CompanyId, x.OriginalAcceptedAtUtc }).HasDatabaseName("ix_pricing_sales_company_accepted");
    }
}

public sealed class PricingSaleRevisionRow
{
    public Guid CompanyId { get; set; }
    public Guid SaleId { get; set; }
    public long AggregateVersion { get; set; }
    public Guid AcceptedOptionId { get; set; }
    public DateTimeOffset OriginalAcceptedAtUtc { get; set; }
    public DateTimeOffset BusinessUpdatedAtUtc { get; set; }
    public bool IsReportableSale { get; set; }
    public decimal SaleUsd { get; set; }
    public decimal CostUsd { get; set; }
    public decimal UtilityUsd { get; set; }
    public decimal SaleCrc { get; set; }
    public decimal CostCrc { get; set; }
    public decimal UtilityCrc { get; set; }
    public DateTimeOffset IngestedAtUtc { get; set; }
    public PricingSaleSnapshotV1 Snapshot() => new(CompanyId, SaleId, AcceptedOptionId, AggregateVersion, OriginalAcceptedAtUtc, BusinessUpdatedAtUtc, IsReportableSale, SaleUsd, CostUsd, UtilityUsd, SaleCrc, CostCrc, UtilityCrc);
    public void SetSnapshot(PricingSaleSnapshotV1 s, DateTimeOffset ingestedAtUtc)
    {
        CompanyId = s.CompanyId;
        SaleId = s.SaleId;
        AggregateVersion = s.AggregateVersion;
        AcceptedOptionId = s.AcceptedOptionId;
        OriginalAcceptedAtUtc = s.OriginalAcceptedAtUtc;
        BusinessUpdatedAtUtc = s.BusinessUpdatedAtUtc;
        IsReportableSale = s.IsReportableSale;
        SaleUsd = s.SaleUsd;
        CostUsd = s.CostUsd;
        UtilityUsd = s.UtilityUsd;
        SaleCrc = s.SaleCrc;
        CostCrc = s.CostCrc;
        UtilityCrc = s.UtilityCrc;
        IngestedAtUtc = ingestedAtUtc;
    }
}

internal sealed class PricingSaleRevisionRowConfiguration : IEntityTypeConfiguration<PricingSaleRevisionRow>
{
    public void Configure(EntityTypeBuilder<PricingSaleRevisionRow> b)
    {
        b.ToTable("pricing_sale_revisions", "analytics");
        b.HasKey(x => new { x.CompanyId, x.SaleId, x.AggregateVersion }).HasName("p_k_pricing_sale_revisions");
        b.Property(x => x.CompanyId).HasColumnName("company_id").HasColumnType("uuid").ValueGeneratedNever();
        b.Property(x => x.SaleId).HasColumnName("sale_id").HasColumnType("uuid").ValueGeneratedNever();
        b.Property(x => x.AggregateVersion).HasColumnName("aggregate_version").HasColumnType("bigint").ValueGeneratedNever();
        b.Property(x => x.AcceptedOptionId).HasColumnName("accepted_option_id").HasColumnType("uuid");
        b.Property(x => x.OriginalAcceptedAtUtc).HasColumnName("original_accepted_at_utc").HasColumnType("timestamp with time zone");
        b.Property(x => x.BusinessUpdatedAtUtc).HasColumnName("business_updated_at_utc").HasColumnType("timestamp with time zone");
        b.Property(x => x.IsReportableSale).HasColumnName("is_reportable_sale").HasColumnType("boolean");
        b.Property(x => x.SaleUsd).HasColumnName("sale_usd").HasPrecision(18, 6).HasColumnType("numeric(18,6)");
        b.Property(x => x.CostUsd).HasColumnName("cost_usd").HasPrecision(18, 6).HasColumnType("numeric(18,6)");
        b.Property(x => x.UtilityUsd).HasColumnName("utility_usd").HasPrecision(18, 6).HasColumnType("numeric(18,6)");
        b.Property(x => x.SaleCrc).HasColumnName("sale_crc").HasPrecision(18, 6).HasColumnType("numeric(18,6)");
        b.Property(x => x.CostCrc).HasColumnName("cost_crc").HasPrecision(18, 6).HasColumnType("numeric(18,6)");
        b.Property(x => x.UtilityCrc).HasColumnName("utility_crc").HasPrecision(18, 6).HasColumnType("numeric(18,6)");
        b.Property(x => x.IngestedAtUtc).HasColumnName("ingested_at_utc").HasColumnType("timestamp with time zone");

    }
}

public sealed class PricingSaleReceiptRow
{
    public Guid EventId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid SaleId { get; set; }
    public long AggregateVersion { get; set; }
    public string SnapshotHash { get; set; } = string.Empty;
    public DateTimeOffset IngestedAtUtc { get; set; }
}

internal sealed class PricingSaleReceiptRowConfiguration : IEntityTypeConfiguration<PricingSaleReceiptRow>
{
    public void Configure(EntityTypeBuilder<PricingSaleReceiptRow> b)
    {
        b.ToTable("pricing_sale_receipts", "analytics");
        b.HasKey(x => x.EventId).HasName("p_k_pricing_sale_receipts");
        b.Property(x => x.EventId).HasColumnName("event_id").HasColumnType("uuid").ValueGeneratedNever();
        b.Property(x => x.CompanyId).HasColumnName("company_id").HasColumnType("uuid");
        b.Property(x => x.SaleId).HasColumnName("sale_id").HasColumnType("uuid");
        b.Property(x => x.AggregateVersion).HasColumnName("aggregate_version").HasColumnType("bigint");
        b.Property(x => x.SnapshotHash).HasColumnName("snapshot_hash").HasColumnType("character varying(64)").HasMaxLength(64).IsRequired();
        b.Property(x => x.IngestedAtUtc).HasColumnName("ingested_at_utc").HasColumnType("timestamp with time zone");

    }
}
