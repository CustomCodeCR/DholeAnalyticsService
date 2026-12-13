using System.Security.Claims;
using Dhole.Analytics.Application.Catalog;
using Dhole.Analytics.Domain.Catalog;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public sealed class CatalogEndpointScopeTests
{
    private sealed class RecordingStore : ICatalogRevisionStore
    {
        public int Calls;
        public Task<CatalogRevision?> LatestAsync(CancellationToken ct) { Calls++; return Task.FromResult<CatalogRevision?>(null); }
        public Task<CatalogRevision?> FindAsync(long revision, CancellationToken ct) { Calls++; return Task.FromResult<CatalogRevision?>(null); }
        public Task<CatalogRevision?> AppendDraftAsync(long expectedRevision, string actor, CatalogDocument document, CancellationToken ct) { Calls++; return Task.FromResult<CatalogRevision?>(null); }
    }
    private static ClaimsPrincipal User(string scope) => new(new ClaimsIdentity([new Claim("scope", scope)], "jwt"));

    [TestMethod]
    [DataRow(CatalogReadAccess.Datasets, CatalogEndpointScopes.DatasetsView)]
    [DataRow(CatalogReadAccess.DatasetDetail, CatalogEndpointScopes.DatasetDetail)]
    [DataRow(CatalogReadAccess.Metrics, CatalogEndpointScopes.MetricsView)]
    public async Task ReadScopesAreIndependent(CatalogReadAccess access, string required)
    {
        var store = new RecordingStore();
        var handler = new GetCatalogHandler(store);
        foreach (var scope in new[] { CatalogEndpointScopes.DatasetsView, CatalogEndpointScopes.DatasetDetail, CatalogEndpointScopes.MetricsView, "analytics.datasource.query", "*" })
        {
            await handler.HandleAsync(new GetCatalogQuery(User(scope), null, "key", 1, access));
            Assert.AreEqual(scope == required ? 1 : 0, store.Calls, scope);
            store.Calls = 0;
        }
    }

    [TestMethod]
    public async Task DraftReadsRequireIndependentCapabilities()
    {
        var store = new RecordingStore();
        var handler = new GetCatalogDraftHandler(store);
        await handler.HandleAsync(new GetCatalogDraftQuery(User(CatalogEndpointScopes.DraftDetail)));
        await handler.HandleAsync(new GetCatalogDraftQuery(User(CatalogEndpointScopes.DraftView), 1));
        await handler.HandleAsync(new GetCatalogDraftQuery(User("analytics.datasource.manage")));
        Assert.AreEqual(0, store.Calls);
        await handler.HandleAsync(new GetCatalogDraftQuery(User(CatalogEndpointScopes.DraftView)));
        await handler.HandleAsync(new GetCatalogDraftQuery(User(CatalogEndpointScopes.DraftDetail), 1));
        Assert.AreEqual(2, store.Calls);
        var save = new SaveCatalogDraftHandler(store);
        var result = await save.HandleAsync(new SaveCatalogDraftCommand(User(CatalogEndpointScopes.DraftView), null!));
        Assert.AreEqual("forbidden", result.Status);
        Assert.AreEqual(2, store.Calls);
    }
}
