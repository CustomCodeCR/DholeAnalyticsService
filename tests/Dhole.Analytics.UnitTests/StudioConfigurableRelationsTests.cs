using System.Security.Claims;
using Dhole.Analytics.Application.Studio;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public sealed class StudioConfigurableRelationsTests
{
    [TestMethod]
    public void UserCanComposeExistingEdgesButNotInventThem()
    {
        var query=new StudioQuery("operations.cases",["CRM_displayName","Pricing_quoNumber"],[new("Count","COUNT()")],Relations:["CRM","Pricing"]);
        Assert.IsTrue(StudioCatalog.ValidShape(query));
        var source=StudioCatalog.Resolve(query)!;
        Assert.AreEqual(2,source.Relationships!.Length);
        Assert.AreEqual("operations.cases",source.BaseDataset);
        Assert.IsFalse(StudioCatalog.ValidShape(query with {Relations=["CRM","CRM"]}));
        Assert.IsFalse(StudioCatalog.ValidShape(query with {Relations=["Unapproved"]}));
        Assert.IsFalse(StudioCatalog.ValidShape(query with {Relations=[]}));
        Assert.IsFalse(StudioCatalog.ValidShape(query with {Dataset="operations.cases.crm",Relations=["Pricing"]}));
    }
    [TestMethod]
    public void EdgeMetadataRequiresBothOwnerPermissions()
    {
        var source=StudioCatalog.Find("operations.cases")!;
        var relation=StudioCatalog.RelationOptions(source).Single(r=>r.Prefix=="CRM");
        var denied=new ClaimsPrincipal(new ClaimsIdentity([new Claim("scope","analytics.datasource.query operations.case.read")],"jwt"));
        var allowed=new ClaimsPrincipal(new ClaimsIdentity([new Claim("scope","analytics.datasource.query operations.case.read crm.account.read")],"jwt"));
        Assert.AreEqual(0,StudioCatalog.RelationFields(denied,source,relation).Length);
        Assert.IsTrue(StudioCatalog.RelationFields(allowed,source,relation).Any(f=>f.Key=="CRM_displayName"));
        Assert.IsFalse(StudioCatalog.CanRead(denied,StudioCatalog.Resolve(new("operations.cases",[],[new("Count","COUNT()")],Relations:["CRM"]))!));
    }
}
