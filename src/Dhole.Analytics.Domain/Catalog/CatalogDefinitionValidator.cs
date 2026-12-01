namespace Dhole.Analytics.Domain.Catalog;

/// <summary>Validates definition metadata; formula syntax and query execution are separate gates.</summary>
public static class CatalogDefinitionValidator
{
    public static IReadOnlyList<string> Validate(
        IReadOnlyList<DataSourceDefinition> sources,
        IReadOnlyList<DatasetDefinition> datasets,
        IReadOnlyList<DatasetRelationshipDefinition> relationships,
        IReadOnlyList<MetricDefinition> metrics)
    {
        var errors = new List<string>();
        static bool Missing(string? value) => string.IsNullOrWhiteSpace(value);
        static bool ValidScopes(IReadOnlyList<string> scopes) =>
            scopes.Count > 0 && scopes.All(s => !string.IsNullOrWhiteSpace(s)) &&
            scopes.Distinct(StringComparer.Ordinal).Count() == scopes.Count;

        foreach (var source in sources)
        {
            if (Missing(source.Key) || Missing(source.OwnerService) ||
                Missing(source.ContractReference) || Missing(source.ContractVersion) ||
                Missing(source.RowAccessPolicyKey) || !ValidScopes(source.RequiredScopes))
                errors.Add($"source.invalid:{source.Key}");
        }
        foreach (var group in sources.GroupBy(s => s.Key, StringComparer.Ordinal).Where(g => g.Count() > 1))
            errors.Add($"source.duplicate:{group.Key}");

        foreach (var dataset in datasets)
        {
            if (!sources.Any(s => s.Key == dataset.SourceKey) ||
                Missing(dataset.Key) || dataset.SchemaVersion < 1 || Missing(dataset.NameEs) ||
                Missing(dataset.NameEn) || Missing(dataset.Description) || Missing(dataset.Grain) ||
                !ValidScopes(dataset.RequiredScopes) || dataset.Fields.Count == 0)
                errors.Add($"dataset.invalid:{dataset.Key}:{dataset.SchemaVersion}");
            if (dataset.CoverageFromUtc is { } from && dataset.CoverageToUtc is { } to && from > to)
                errors.Add($"dataset.coverage:{dataset.Key}");
            if (dataset.State == PublicationState.Published &&
                (dataset.Availability == DataAvailability.Unavailable ||
                 dataset.LastSuccessfulProjectionUtc is null ||
                 !sources.Any(s => s.Key == dataset.SourceKey && s.Availability != DataAvailability.Unavailable)))
                errors.Add($"dataset.unavailable:{dataset.Key}");
            foreach (var field in dataset.Fields)
            {
                if (Missing(field.Key) || Missing(field.NameEs) || Missing(field.NameEn) ||
                    Missing(field.Description) || !ValidScopes(field.RequiredScopes) ||
                    (field.Role == FieldRole.Measure && field.DataType is not (FieldDataType.Decimal or FieldDataType.Integer)) ||
                    (field.DataType == FieldDataType.DateTimeUtc && field.TimeZone != "UTC") ||
                    (field.Currency is not null && field.DataType != FieldDataType.Decimal))
                    errors.Add($"field.invalid:{dataset.Key}:{field.Key}");
            }
            foreach (var group in dataset.Fields.GroupBy(f => f.Key, StringComparer.Ordinal).Where(g => g.Count() > 1))
                errors.Add($"field.duplicate:{dataset.Key}:{group.Key}");
        }
        foreach (var group in datasets.GroupBy(d => (d.Key, d.SchemaVersion)).Where(g => g.Count() > 1))
            errors.Add($"dataset.duplicate:{group.Key.Key}:{group.Key.SchemaVersion}");

        foreach (var relationship in relationships)
        {
            var from = datasets.FirstOrDefault(d => d.Key == relationship.FromDataset && d.SchemaVersion == relationship.FromSchemaVersion)?
                .Fields.FirstOrDefault(f => f.Key == relationship.FromField);
            var to = datasets.FirstOrDefault(d => d.Key == relationship.ToDataset && d.SchemaVersion == relationship.ToSchemaVersion)?
                .Fields.FirstOrDefault(f => f.Key == relationship.ToField);
            if (Missing(relationship.Key) || from is null || to is null || from.DataType != to.DataType ||
                (relationship.Approved && relationship.Cardinality == RelationshipCardinality.ManyToMany))
                errors.Add($"relationship.invalid:{relationship.Key}");
        }
        foreach (var group in relationships.GroupBy(r => r.Key, StringComparer.Ordinal).Where(g => g.Count() > 1))
            errors.Add($"relationship.duplicate:{group.Key}");

        foreach (var metric in metrics)
        {
            var dataset = datasets.FirstOrDefault(d => d.Key == metric.DatasetKey && d.SchemaVersion == metric.DatasetSchemaVersion);
            if (Missing(metric.Key) || metric.Version < 1 || Missing(metric.NameEs) || Missing(metric.NameEn) ||
                Missing(metric.OwnerService) || Missing(metric.Definition) || Missing(metric.Formula) ||
                Missing(metric.InclusionRule) || Missing(metric.ExclusionRule) ||
                !ValidScopes(metric.RequiredScopes) || dataset is null ||
                metric.FieldDependencies.Any(key => !dataset.Fields.Any(f => f.Key == key)) ||
                (metric.State == PublicationState.Published && dataset.State != PublicationState.Published))
                errors.Add($"metric.invalid:{metric.Key}:{metric.Version}");
        }
        foreach (var group in metrics.GroupBy(m => (m.Key, m.Version)).Where(g => g.Count() > 1))
            errors.Add($"metric.duplicate:{group.Key.Key}:{group.Key.Version}");
        return errors;
    }
}
