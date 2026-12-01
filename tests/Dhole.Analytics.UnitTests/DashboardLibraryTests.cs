using Dhole.Analytics.Application.Dashboards;
using Dhole.Analytics.Application.Studio;
using Microsoft.VisualStudio.TestTools.UnitTesting;
[TestClass]
public sealed class DashboardLibraryTests
{
    [TestMethod]
    public void ShareStripsLiteralFiltersAndCustomExpressions()
    {
        var query=new StudioQuery("pricing.quotes",[],[new("Private","COUNT_IF(clientName = 'Private')")],[new("clientName","Private")]);
        var widget=new DashboardWidget(Guid.NewGuid(),"studio","kpi","none","small","Private",Query:query);
        var layout=new DashboardLayout(Guid.NewGuid(),"Template",null,null,[widget]);
        var shared=DashboardLibraryPolicy.Template(layout)!;
        Assert.IsNull(shared.Widgets[0].Title);
        Assert.AreEqual(0,shared.Widgets[0].Query!.Filters!.Length);
        Assert.AreEqual("COUNT()",shared.Widgets[0].Query!.Measures[0].Expression);
        Assert.IsTrue(WorkspacePolicy.Valid(new([shared],shared.Id)));
        Assert.IsFalse(WorkspacePolicy.Valid(new([shared],Guid.NewGuid())));
    }
    [TestMethod]
    public void AudienceMustBeExplicit()
    {
        Assert.IsNull(DashboardLibraryPolicy.Normalize(new(Guid.NewGuid(),"everyone","*")));
        Assert.IsNull(DashboardLibraryPolicy.Normalize(new(Guid.NewGuid(),"user","*")));
        Assert.AreEqual("PRICING",DashboardLibraryPolicy.Normalize(new(Guid.NewGuid(),"role","Pricing"))!.Audience);
    }
}
