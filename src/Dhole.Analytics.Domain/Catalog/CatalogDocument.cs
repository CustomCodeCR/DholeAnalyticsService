namespace Dhole.Analytics.Domain.Catalog;

/// <summary>Immutable, versioned catalog metadata; not a business-data projection.</summary>
public sealed record CatalogDocument(
    IReadOnlyList<DataSourceDefinition> Sources,
    IReadOnlyList<DatasetDefinition> Datasets,
    IReadOnlyList<DatasetRelationshipDefinition> Relationships,
    IReadOnlyList<MetricDefinition> Metrics);

public sealed record CatalogRevision(
    long Revision, DateTimeOffset CreatedAtUtc, string CreatedBy, CatalogDocument Document);

public static class CatalogDraftRules
{
    public static IReadOnlyList<string> Validate(CatalogDocument? document)
    {
        if (document?.Sources is null || document.Datasets is null ||
            document.Relationships is null || document.Metrics is null)
            return ["catalog.document.invalid"];
        if (document.Sources.Any(s => s is null || s.RequiredScopes is null) ||
            document.Datasets.Any(d => d is null || d.RequiredScopes is null ||
                d.Fields is null || d.Fields.Any(f => f is null || f.RequiredScopes is null)) ||
            document.Relationships.Any(r => r is null) ||
            document.Metrics.Any(m => m is null || m.RequiredScopes is null || m.FieldDependencies is null))
            return ["catalog.document.invalid"];
        var errors = CatalogDefinitionValidator.Validate(document.Sources, document.Datasets,
            document.Relationships, document.Metrics).ToList();
        // The caller cannot manufacture evidence of ingestion, freshness, approved joins or publication.
        if (document.Sources.Any(s => s.Availability != DataAvailability.Unavailable) ||
            document.Datasets.Any(d => d.State != PublicationState.Draft ||
                d.Availability != DataAvailability.Unavailable || d.LastSuccessfulProjectionUtc is not null ||
                d.CoverageFromUtc is not null || d.CoverageToUtc is not null) ||
            document.Metrics.Any(m => m.State != PublicationState.Draft) ||
            document.Relationships.Any(r => r.Approved))
            errors.Add("catalog.publication.evidence.required");
        if (document.Datasets.SelectMany(d => d.Fields).Any(f =>
                !Enum.IsDefined(f.DataType) || !Enum.IsDefined(f.Role) || !Enum.IsDefined(f.Sensitivity)) ||
            document.Relationships.Any(r => !Enum.IsDefined(r.Cardinality)))
            errors.Add("catalog.enum.invalid");
        return errors;
    }
}
