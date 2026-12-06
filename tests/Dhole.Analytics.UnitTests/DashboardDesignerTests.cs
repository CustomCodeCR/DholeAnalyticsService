using Dhole.Analytics.Application.Dashboards;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public class DashboardDesignerTests
{
    private static WorkspaceDocument Document(DashboardWidget widget) =>
        new(new[] { new DashboardLayout(Guid.NewGuid(), "Report", null, null, new[] { widget }) });

    [TestMethod]
    public void OldLayoutsRemainValid()
    {
        Assert.IsTrue(WorkspacePolicy.Valid(Document(new(Guid.NewGuid(), "pricing.sales.count", "kpi", "none", "small", null))));
    }

    [TestMethod]
    public void NewOperationalMetricCanBeGroupedAndFiltered()
    {
        Assert.IsTrue(WorkspacePolicy.Valid(Document(new(Guid.NewGuid(), "pricing.requests.sla", "table", "priority", "wide", "SLA", "seller", "Team A", "desc", 25))));
    }

    [TestMethod]
    public void UnsupportedDimensionsAndUnboundedLimitsAreRejected()
    {
        var w = new DashboardWidget(Guid.NewGuid(), "pricing.pending.total", "bar", "stage", "small", null);
        Assert.IsTrue(WorkspacePolicy.Valid(Document(w)));
        Assert.IsFalse(WorkspacePolicy.Valid(Document(w with { Group = "priority" })));
        Assert.IsFalse(WorkspacePolicy.Valid(Document(w with { Limit = 501 })));
        Assert.IsFalse(WorkspacePolicy.Valid(Document(w with { FilterGroup = "seller" })));
        Assert.IsFalse(WorkspacePolicy.Valid(Document(w with { Kind = "line" })));
        Assert.IsFalse(WorkspacePolicy.Valid(Document(w with { Metric = "crm.accounts", Group = "seller" })));
    }
}
