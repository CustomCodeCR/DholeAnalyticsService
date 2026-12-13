using System.Security.Claims;

namespace Dhole.Analytics.Application;

public static class AnalyticsEndpointScopes
{
    public const string Status = "dhole.analytics.status.view";
    public const string WorkspaceView = "dhole.analytics.workspace.view";
    public const string WorkspaceSave = "dhole.analytics.workspace.save";
    public const string FormulaPreview = "dhole.analytics.formulas.preview";
    public const string StudioDatasets = "dhole.analytics.studio.datasets.view";
    public const string StudioQuery = "dhole.analytics.studio.query.execute";

    public static bool CanPreviewFormula(ClaimsPrincipal user) =>
        AnalyticsAuthorization.HasScope(user, WorkspaceView) &&
        AnalyticsAuthorization.HasScope(user, FormulaPreview);

    public static bool CanUseStudio(ClaimsPrincipal user, string endpointScope) =>
        (endpointScope is StudioDatasets or StudioQuery) &&
        AnalyticsAuthorization.HasScope(user, WorkspaceView) &&
        AnalyticsAuthorization.HasScope(user, endpointScope);
}
