using System.Security.Claims;
using Dhole.Analytics.Application.Dashboards;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public class WorkspaceDuplicationTests
{
    private static readonly Guid Owner = Guid.NewGuid();
    private static ClaimsPrincipal User(string scope) => new(new ClaimsIdentity(
        [new("user_id", Owner.ToString()), new("scope", $"analytics.dashboard.view {scope}")], "test"));

    [TestMethod]
    public async Task DashboardCopyGetsIndependentIdsAndKeepsConfiguration()
    {
        var store = new WorkspaceStore();
        var source = store.Workspace.Document.Dashboards.Single();

        var result = await new DuplicateWorkspaceItemHandler(store).HandleAsync(
            new(User("analytics.dashboard.create"), source.Id, null, new(4, "Copia")));

        Assert.AreEqual("saved", result.Status);
        Assert.AreEqual(5L, store.Workspace.Revision);
        Assert.AreSame(source, store.Workspace.Document.Dashboards[0]);
        var copy = store.Workspace.Document.Dashboards[1];
        Assert.AreEqual("Copia", copy.Name);
        Assert.AreNotEqual(source.Id, copy.Id);
        Assert.AreNotEqual(source.Widgets[0].Id, copy.Widgets[0].Id);
        Assert.AreEqual(source.Widgets[0].Metric, copy.Widgets[0].Metric);
    }

    [TestMethod]
    public async Task WidgetCopyRequiresEditPermissionAndCurrentRevision()
    {
        var store = new WorkspaceStore();
        var handler = new DuplicateWorkspaceItemHandler(store);
        var dashboard = store.Workspace.Document.Dashboards.Single();
        var widget = dashboard.Widgets.Single();
        var command = new DuplicateWorkspaceItemCommand(
            User("analytics.dashboard.edit"), dashboard.Id, widget.Id, new(4));

        Assert.AreEqual("forbidden", (await handler.HandleAsync(command with
        {
            User = User("analytics.dashboard.create")
        })).Status);
        Assert.AreEqual("conflict", (await handler.HandleAsync(command with { Request = new(3) })).Status);
        Assert.AreEqual("missing", (await handler.HandleAsync(command with { WidgetId = Guid.NewGuid() })).Status);
        Assert.AreEqual("saved", (await handler.HandleAsync(command)).Status);
        var widgets = store.Workspace.Document.Dashboards.Single().Widgets;
        Assert.AreEqual(2, widgets.Count);
        Assert.AreEqual(widget with { Id = widgets[1].Id }, widgets[1]);
        Assert.AreNotEqual(widget.Id, widgets[1].Id);
    }

    private sealed class WorkspaceStore : IDashboardWorkspaceStore
    {
        public DashboardWorkspace Workspace { get; private set; } = new(4, new([
            new(Guid.NewGuid(), "Ventas", null, null, [
                new(Guid.NewGuid(), "pricing.sales.count", "kpi", "none", "small", null)
            ])
        ]));

        public Task<DashboardWorkspace> ReadAsync(Guid owner, CancellationToken ct)
        {
            Assert.AreEqual(Owner, owner);
            return Task.FromResult(Workspace);
        }

        public Task<DashboardWorkspace?> SaveAsync(Guid owner, long revision, WorkspaceDocument document, CancellationToken ct)
        {
            Assert.AreEqual(Owner, owner);
            Assert.AreEqual(Workspace.Revision, revision);
            Workspace = new(revision + 1, document);
            return Task.FromResult<DashboardWorkspace?>(Workspace);
        }
    }
}
