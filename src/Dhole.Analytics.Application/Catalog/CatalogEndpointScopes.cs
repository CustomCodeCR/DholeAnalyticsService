namespace Dhole.Analytics.Application.Catalog;

public enum CatalogReadAccess { Datasets, DatasetDetail, Metrics }

public static class CatalogEndpointScopes
{
    public const string DatasetsView = "dhole.analytics.datasets.view";
    public const string DatasetDetail = "dhole.analytics.datasets.view-detail";
    public const string MetricsView = "dhole.analytics.metrics.view";
    public const string DraftView = "dhole.analytics.catalog-drafts.view";
    public const string DraftDetail = "dhole.analytics.catalog-drafts.view-detail";
    public const string DraftCreate = "dhole.analytics.catalog-drafts.create";
    public static string? ReadScope(CatalogReadAccess access) => access switch
    {
        CatalogReadAccess.Datasets => DatasetsView,
        CatalogReadAccess.DatasetDetail => DatasetDetail,
        CatalogReadAccess.Metrics => MetricsView,
        _ => null
    };
}
