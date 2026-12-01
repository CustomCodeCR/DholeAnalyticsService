using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dhole.Analytics.Persistence.Catalog;

internal sealed class CatalogRevisionConfiguration : IEntityTypeConfiguration<CatalogRevisionRow>
{
    public void Configure(EntityTypeBuilder<CatalogRevisionRow> b)
    {
        b.ToTable("catalog_revisions", "analytics");
        b.HasKey(x => x.Revision).HasName("p_k_catalog_revisions");
        b.Property(x => x.Revision).HasColumnName("revision").ValueGeneratedNever();
        b.Property(x => x.CreatedAtUtc).HasColumnName("created_at_utc").IsRequired();
        b.Property(x => x.CreatedBy).HasColumnName("created_by").HasMaxLength(36).IsRequired();
        b.Property(x => x.DocumentJson).HasColumnName("document_json").HasColumnType("jsonb").IsRequired();
    }
}
