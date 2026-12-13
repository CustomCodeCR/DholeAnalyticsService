using System.Security.Claims;
using Dhole.Analytics.Application;
using Dhole.Analytics.Application.Dashboards;
using Dhole.Analytics.Application.Preview;
using Dhole.Analytics.Application.Studio;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public class WorkspaceEndpointScopeTests
{
    private static ClaimsPrincipal User(params string[] scopes) => new(new ClaimsIdentity(
        scopes.Select(s => new Claim("scope", s)).Append(new Claim("sub", Guid.NewGuid().ToString())), "jwt"));

    [TestMethod]
    public async Task PreviewNeedsExactScopeAndWorkspaceRead()
    {
        var handler = new FormulaPreviewHandler();
        foreach (var user in new[] { User("analytics.dashboard.view", "analytics.formula.create"), User(AnalyticsEndpointScopes.FormulaPreview), User(AnalyticsEndpointScopes.WorkspaceView, AnalyticsEndpointScopes.StudioQuery) })
            Assert.AreEqual("forbidden", (await handler.HandleAsync(new(user,"COUNT()"))).Status);
        Assert.AreEqual("ok", (await handler.HandleAsync(new(User(AnalyticsEndpointScopes.WorkspaceView, AnalyticsEndpointScopes.FormulaPreview),"COUNT()"))).Status);
    }

    [TestMethod]
    public void StudioCatalogAndQueryDoNotImplyOneAnother()
    {
        var d = StudioCatalog.Find("pricing.sales.usd")!;
        var catalog = User(AnalyticsEndpointScopes.WorkspaceView, AnalyticsEndpointScopes.StudioDatasets, "pricing.rate-request.view-all");
        Assert.IsTrue(StudioCatalog.CanRead(catalog,d,AnalyticsEndpointScopes.StudioDatasets));
        Assert.IsFalse(StudioCatalog.CanRead(catalog,d,AnalyticsEndpointScopes.StudioQuery));
        Assert.IsFalse(StudioCatalog.CanRead(User(AnalyticsEndpointScopes.WorkspaceView, AnalyticsEndpointScopes.StudioQuery),d,AnalyticsEndpointScopes.StudioQuery));
        Assert.IsFalse(StudioCatalog.CanRead(User(AnalyticsEndpointScopes.WorkspaceView, AnalyticsEndpointScopes.StudioQuery),d,"analytics.datasource.query"));
        Assert.IsNull(WorkspacePolicy.Owner(User(AnalyticsEndpointScopes.Status)));
        Assert.IsNotNull(WorkspacePolicy.Owner(catalog));
    }
}
