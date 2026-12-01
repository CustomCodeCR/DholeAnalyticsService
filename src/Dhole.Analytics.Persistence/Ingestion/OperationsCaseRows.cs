using Dhole.Analytics.Contracts.Ingestion;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dhole.Analytics.Persistence.Ingestion;

public sealed class OperationsCaseCurrentRow
{
    public Guid CompanyId { get; set; }
    public Guid CaseId { get; set; }
    public long AggregateVersion { get; set; }
    public string Idtra { get; set; } = string.Empty;
    public Guid AccountId { get; set; }
    public Guid? SourceQuoteId { get; set; }
    public Guid? SourceQuoteOptionId { get; set; }
    public string ModalityCode { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string ApertureType { get; set; } = string.Empty;
    public string? OriginCountryCode { get; set; }
    public string? DestinationCountryCode { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
    public DateTimeOffset IngestedAtUtc { get; set; }
    public OperationsCaseSnapshotV1 Snapshot() => new(CompanyId, CaseId, AggregateVersion, Idtra, AccountId, SourceQuoteId, SourceQuoteOptionId, ModalityCode, Status, ApertureType, OriginCountryCode, DestinationCountryCode, CreatedAtUtc, UpdatedAtUtc);
    public void SetSnapshot(OperationsCaseSnapshotV1 s, DateTimeOffset ingestedAtUtc)
    {
        CompanyId = s.CompanyId;
        CaseId = s.CaseId;
        AggregateVersion = s.AggregateVersion;
        Idtra = s.Idtra;
        AccountId = s.AccountId;
        SourceQuoteId = s.SourceQuoteId;
        SourceQuoteOptionId = s.SourceQuoteOptionId;
        ModalityCode = s.ModalityCode;
        Status = s.Status;
        ApertureType = s.ApertureType;
        OriginCountryCode = s.OriginCountryCode;
        DestinationCountryCode = s.DestinationCountryCode;
        CreatedAtUtc = s.CreatedAtUtc;
        UpdatedAtUtc = s.UpdatedAtUtc;
        IngestedAtUtc = ingestedAtUtc;
    }
}

internal sealed class OperationsCaseCurrentRowConfiguration : IEntityTypeConfiguration<OperationsCaseCurrentRow>
{
    public void Configure(EntityTypeBuilder<OperationsCaseCurrentRow> b)
    {
        b.ToTable("operations_cases_current", "analytics");
        b.HasKey(x => new { x.CompanyId, x.CaseId }).HasName("p_k_operations_cases_current");
        b.Property(x => x.CompanyId).ValueGeneratedNever().HasColumnName("company_id").HasColumnType("uuid");
        b.Property(x => x.CaseId).ValueGeneratedNever().HasColumnName("case_id").HasColumnType("uuid");
        b.Property(x => x.AggregateVersion).IsConcurrencyToken().HasColumnName("aggregate_version").HasColumnType("bigint");
        b.Property(x => x.Idtra).HasColumnName("idtra").HasColumnType("character varying(100)").HasMaxLength(100).IsRequired();
        b.Property(x => x.AccountId).HasColumnName("account_id").HasColumnType("uuid");
        b.Property(x => x.SourceQuoteId).HasColumnName("source_quote_id").HasColumnType("uuid");
        b.Property(x => x.SourceQuoteOptionId).HasColumnName("source_quote_option_id").HasColumnType("uuid");
        b.Property(x => x.ModalityCode).HasColumnName("modality_code").HasColumnType("character varying(64)").HasMaxLength(64).IsRequired();
        b.Property(x => x.Status).HasColumnName("status").HasColumnType("character varying(64)").HasMaxLength(64).IsRequired();
        b.Property(x => x.ApertureType).HasColumnName("aperture_type").HasColumnType("character varying(64)").HasMaxLength(64).IsRequired();
        b.Property(x => x.OriginCountryCode).HasColumnName("origin_country_code").HasColumnType("character varying(16)").HasMaxLength(16);
        b.Property(x => x.DestinationCountryCode).HasColumnName("destination_country_code").HasColumnType("character varying(16)").HasMaxLength(16);
        b.Property(x => x.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType("timestamp with time zone");
        b.Property(x => x.UpdatedAtUtc).HasColumnName("updated_at_utc").HasColumnType("timestamp with time zone");
        b.Property(x => x.IngestedAtUtc).HasColumnName("ingested_at_utc").HasColumnType("timestamp with time zone");
        b.HasIndex(x => new { x.CompanyId, x.CreatedAtUtc }).HasDatabaseName("ix_operations_cases_company_created");
    }
}

public sealed class OperationsCaseRevisionRow
{
    public Guid CompanyId { get; set; }
    public Guid CaseId { get; set; }
    public long AggregateVersion { get; set; }
    public string Idtra { get; set; } = string.Empty;
    public Guid AccountId { get; set; }
    public Guid? SourceQuoteId { get; set; }
    public Guid? SourceQuoteOptionId { get; set; }
    public string ModalityCode { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string ApertureType { get; set; } = string.Empty;
    public string? OriginCountryCode { get; set; }
    public string? DestinationCountryCode { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
    public DateTimeOffset IngestedAtUtc { get; set; }
    public OperationsCaseSnapshotV1 Snapshot() => new(CompanyId, CaseId, AggregateVersion, Idtra, AccountId, SourceQuoteId, SourceQuoteOptionId, ModalityCode, Status, ApertureType, OriginCountryCode, DestinationCountryCode, CreatedAtUtc, UpdatedAtUtc);
    public void SetSnapshot(OperationsCaseSnapshotV1 s, DateTimeOffset ingestedAtUtc)
    {
        CompanyId = s.CompanyId;
        CaseId = s.CaseId;
        AggregateVersion = s.AggregateVersion;
        Idtra = s.Idtra;
        AccountId = s.AccountId;
        SourceQuoteId = s.SourceQuoteId;
        SourceQuoteOptionId = s.SourceQuoteOptionId;
        ModalityCode = s.ModalityCode;
        Status = s.Status;
        ApertureType = s.ApertureType;
        OriginCountryCode = s.OriginCountryCode;
        DestinationCountryCode = s.DestinationCountryCode;
        CreatedAtUtc = s.CreatedAtUtc;
        UpdatedAtUtc = s.UpdatedAtUtc;
        IngestedAtUtc = ingestedAtUtc;
    }
}

internal sealed class OperationsCaseRevisionRowConfiguration : IEntityTypeConfiguration<OperationsCaseRevisionRow>
{
    public void Configure(EntityTypeBuilder<OperationsCaseRevisionRow> b)
    {
        b.ToTable("operations_case_revisions", "analytics");
        b.HasKey(x => new { x.CompanyId, x.CaseId, x.AggregateVersion }).HasName("p_k_operations_case_revisions");
        b.Property(x => x.CompanyId).ValueGeneratedNever().HasColumnName("company_id").HasColumnType("uuid");
        b.Property(x => x.CaseId).ValueGeneratedNever().HasColumnName("case_id").HasColumnType("uuid");
        b.Property(x => x.AggregateVersion).ValueGeneratedNever().HasColumnName("aggregate_version").HasColumnType("bigint");
        b.Property(x => x.Idtra).HasColumnName("idtra").HasColumnType("character varying(100)").HasMaxLength(100).IsRequired();
        b.Property(x => x.AccountId).HasColumnName("account_id").HasColumnType("uuid");
        b.Property(x => x.SourceQuoteId).HasColumnName("source_quote_id").HasColumnType("uuid");
        b.Property(x => x.SourceQuoteOptionId).HasColumnName("source_quote_option_id").HasColumnType("uuid");
        b.Property(x => x.ModalityCode).HasColumnName("modality_code").HasColumnType("character varying(64)").HasMaxLength(64).IsRequired();
        b.Property(x => x.Status).HasColumnName("status").HasColumnType("character varying(64)").HasMaxLength(64).IsRequired();
        b.Property(x => x.ApertureType).HasColumnName("aperture_type").HasColumnType("character varying(64)").HasMaxLength(64).IsRequired();
        b.Property(x => x.OriginCountryCode).HasColumnName("origin_country_code").HasColumnType("character varying(16)").HasMaxLength(16);
        b.Property(x => x.DestinationCountryCode).HasColumnName("destination_country_code").HasColumnType("character varying(16)").HasMaxLength(16);
        b.Property(x => x.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType("timestamp with time zone");
        b.Property(x => x.UpdatedAtUtc).HasColumnName("updated_at_utc").HasColumnType("timestamp with time zone");
        b.Property(x => x.IngestedAtUtc).HasColumnName("ingested_at_utc").HasColumnType("timestamp with time zone");
        b.HasIndex(x => new { x.CompanyId, x.UpdatedAtUtc }).HasDatabaseName("ix_operations_revisions_company_updated");
    }
}

public sealed class OperationsCaseReceiptRow
{
    public Guid EventId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid CaseId { get; set; }
    public long AggregateVersion { get; set; }
    public string SnapshotHash { get; set; } = string.Empty;
    public DateTimeOffset IngestedAtUtc { get; set; }

}

internal sealed class OperationsCaseReceiptRowConfiguration : IEntityTypeConfiguration<OperationsCaseReceiptRow>
{
    public void Configure(EntityTypeBuilder<OperationsCaseReceiptRow> b)
    {
        b.ToTable("operations_case_receipts", "analytics");
        b.HasKey(x => x.EventId).HasName("p_k_operations_case_receipts");
        b.Property(x => x.EventId).ValueGeneratedNever().HasColumnName("event_id").HasColumnType("uuid");
        b.Property(x => x.CompanyId).HasColumnName("company_id").HasColumnType("uuid");
        b.Property(x => x.CaseId).HasColumnName("case_id").HasColumnType("uuid");
        b.Property(x => x.AggregateVersion).HasColumnName("aggregate_version").HasColumnType("bigint");
        b.Property(x => x.SnapshotHash).HasColumnName("snapshot_hash").HasColumnType("character varying(64)").HasMaxLength(64).IsRequired();
        b.Property(x => x.IngestedAtUtc).HasColumnName("ingested_at_utc").HasColumnType("timestamp with time zone");

    }
}
