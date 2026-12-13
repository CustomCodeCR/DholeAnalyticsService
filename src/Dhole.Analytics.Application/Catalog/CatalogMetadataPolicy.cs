using System.Security.Claims;
using Dhole.Analytics.Domain.Catalog;

namespace Dhole.Analytics.Application.Catalog;

/// <summary>Fail-closed metadata visibility; never grants access to source records or query execution.</summary>
public static class CatalogMetadataPolicy
{
    public const string QueryScope = "analytics.datasource.query";

    private static bool HasAll(ClaimsPrincipal user, IReadOnlyList<string> scopes) =>
        scopes.Count > 0 && scopes.All(scope => AnalyticsAuthorization.HasScope(user, scope));

    public static IReadOnlyList<DatasetFieldDefinition> VisibleFields(
        ClaimsPrincipal user, DataSourceDefinition source, DatasetDefinition dataset) =>
        VisibleFieldsForScope(user, source, dataset, QueryScope);

    internal static IReadOnlyList<DatasetFieldDefinition> VisibleFieldsForScope(
        ClaimsPrincipal user, DataSourceDefinition source, DatasetDefinition dataset, string requiredScope)
    {
        if (!AnalyticsAuthorization.HasScope(user, requiredScope) ||
            !HasAll(user, source.RequiredScopes) || !HasAll(user, dataset.RequiredScopes) ||
            source.Key != dataset.SourceKey || source.Availability == DataAvailability.Unavailable ||
            string.IsNullOrWhiteSpace(source.RowAccessPolicyKey) ||
            dataset.State != PublicationState.Published || dataset.Availability == DataAvailability.Unavailable ||
            dataset.LastSuccessfulProjectionUtc is null)
            return [];
        return dataset.Fields.Where(field => HasAll(user, field.RequiredScopes)).ToArray();
    }

    public static bool CanSeeMetric(ClaimsPrincipal user, DataSourceDefinition source,
        DatasetDefinition dataset, MetricDefinition metric) =>
        CanSeeMetricForScope(user, source, dataset, metric, QueryScope);

    internal static bool CanSeeMetricForScope(ClaimsPrincipal user, DataSourceDefinition source,
        DatasetDefinition dataset, MetricDefinition metric, string requiredScope)
    {
        var fields = VisibleFieldsForScope(user, source, dataset, requiredScope);
        return fields.Count > 0 && metric.State == PublicationState.Published &&
            metric.DatasetKey == dataset.Key && metric.DatasetSchemaVersion == dataset.SchemaVersion &&
            HasAll(user, metric.RequiredScopes) &&
            metric.FieldDependencies.All(key => fields.Any(field => field.Key == key));
    }
}
