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
    public void LiveDashboardRejectsLiteralFiltersAndDoesNotChangeFormula()
    {
        var query=new StudioQuery("pricing.quotes",["month"],[new("Count","COUNT()",Window:"ytd")]);
        var widget=new DashboardWidget(Guid.NewGuid(),"studio","line","none","small","Title",Query:query);
        var layout=new DashboardLayout(Guid.NewGuid(),"Shared",null,null,[widget]);
        var shared=DashboardLibraryPolicy.LiveTemplate(layout)!;
        Assert.AreEqual("COUNT()",shared.Widgets[0].Query!.Measures[0].Expression);
        Assert.AreEqual("ytd",shared.Widgets[0].Query!.Measures[0].Window);
        Assert.IsNull(DashboardLibraryPolicy.LiveTemplate(layout with {Widgets=[widget with {Query=query with {Filters=[new("clientName","Private")]}}]}));
        Assert.IsNull(DashboardLibraryPolicy.LiveTemplate(layout with {Widgets=[widget with {Query=query with {Measures=[new("Private","COUNT_IF(clientName = 'Private')")]}}]}));
    }
    [TestMethod]
    public void TeamAndDepartmentAudienceMustMatchOwnerMembership()
    {
        var company=Guid.NewGuid();var team=Guid.NewGuid();var key=company.ToString()+"/"+team.ToString();
        var request=new PublishDashboardRequest(Guid.NewGuid(),"team",key,true);
        Assert.IsNotNull(DashboardLibraryPolicy.Normalize(request));
        Assert.IsFalse(DashboardLibraryPolicy.CanPublishToOperations(request,[]));
        Assert.IsTrue(DashboardLibraryPolicy.CanPublishToOperations(request,[new("team",key,"Team")]));
        Assert.IsFalse(DashboardLibraryPolicy.CanPublishToOperations(request,[new("team",Guid.NewGuid().ToString()+"/"+team.ToString(),"Other company")]));
        Assert.IsNull(DashboardLibraryPolicy.Normalize(request with {Audience="*"}));
        Assert.IsTrue(DashboardLibraryPolicy.IsOperationsAudience("department",company.ToString()+"/COORDINACION_ORIGEN"));
    }
    [TestMethod]
    public void AudienceMustBeExplicit()
    {
        Assert.IsNull(DashboardLibraryPolicy.Normalize(new(Guid.NewGuid(),"everyone","*")));
        Assert.IsNull(DashboardLibraryPolicy.Normalize(new(Guid.NewGuid(),"user","*")));
        Assert.AreEqual("PRICING",DashboardLibraryPolicy.Normalize(new(Guid.NewGuid(),"role","Pricing"))!.Audience);
    }

    [TestMethod]
    public void RadarAndPolarChartsFollowMeasureShape()
    {
        var query=new StudioQuery("pricing.quotes",["status"],[new("Count","COUNT()")]);
        var widget=new DashboardWidget(Guid.NewGuid(),"studio","radar","none","wide",null,Query:query);
        var layout=new DashboardLayout(Guid.NewGuid(),"Report",null,null,[widget]);
        Assert.IsTrue(WorkspacePolicy.Valid(new([layout])));
        Assert.IsTrue(WorkspacePolicy.Valid(new([layout with {Widgets=[widget with {Kind="polarArea"}]}])));
        Assert.IsFalse(WorkspacePolicy.Valid(new([layout with {Widgets=[widget with {Kind="polarArea",Query=query with {Measures=[new("A","COUNT()"),new("B","COUNT()")]}}]}])));
    }
}
