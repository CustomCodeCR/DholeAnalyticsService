using System.Text.Json;
using System.Security.Claims;
using Dhole.Analytics.Application.Studio;
using Dhole.Analytics.Application.Formulas;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public class StudioRelationshipTests
{
    private static JsonElement Row(string json)=>JsonSerializer.Deserialize<JsonElement>(json);
    [TestMethod]
    public void ManyToOneDoesNotMultiplyLeftGrainAndDropsInvisibleRows()
    {
        const string account="11111111-1111-1111-1111-111111111111";
        var left=new[]{Row("{\"accountId\":\""+account+"\",\"status\":\"Open\"}"),Row("{\"accountId\":\""+account+"\",\"status\":\"Done\"}"),Row("{\"accountId\":\"22222222-2222-2222-2222-222222222222\"}")};
        var right=new[]{Row("{\"id\":\""+account+"\",\"displayName\":\"A\"}")};
        var rel=new StudioRelationship("crm.accounts","accountId","CRM",["displayName"]);
        var joined=StudioJoin.Apply(left,right,rel,"id",default);
        Assert.AreEqual(2,joined.Count);
        Assert.AreEqual("A",joined[0].GetProperty("CRM_displayName").GetString());
        Assert.ThrowsExactly<FormulaException>(()=>StudioJoin.Apply(left,[right[0],right[0]],rel,"id",default));
    }
    [TestMethod]
    public void BothOwnersMustAuthorizeCrossDomainMetadata()
    {
        var dataset=StudioCatalog.Find("operations.cases.crm")!;
        var u=new ClaimsPrincipal(new ClaimsIdentity([new Claim("scope","analytics.datasource.query operations.case.read")],"jwt"));
        Assert.IsFalse(StudioCatalog.CanRead(u,dataset));
        var allowed=new ClaimsPrincipal(new ClaimsIdentity([new Claim("scope","analytics.datasource.query operations.case.read crm.account.read")],"jwt"));
        Assert.IsTrue(StudioCatalog.CanRead(allowed,dataset));
        Assert.IsTrue(StudioCatalog.Fields(allowed,dataset).Any(f=>f.Key=="CRM_displayName"));
        Assert.IsFalse(StudioCatalog.Find("operations.cases.pricing")!.Fields.Any(f=>f.Key.Contains("totalSaleAmount")));
    }
    [TestMethod]
    public void ConditionalSumUsesRealRows()
    {
        var d=StudioCatalog.Find("operations.cases")!;
        var query=new StudioQuery(d.Key,[],[new("High","SUM_IF(priority,status = 'Open')")]);
        var result=StudioEngine.Execute(query,d,d.Fields,[Row("{\"priority\":5,\"status\":\"Open\"}"),Row("{\"priority\":9,\"status\":\"Closed\"}")],default);
        Assert.AreEqual(5m,result.Rows[0].Values[0]);
    }

    [TestMethod]
    public void OptionalRelationPreservesLeftGrainAndNeverInventsRestrictedFields()
    {
        const string account="11111111-1111-1111-1111-111111111111";
        var left=new[]{Row("""{"accountId":"11111111-1111-1111-1111-111111111111","status":"Open"}"""),Row("""{"accountId":"22222222-2222-2222-2222-222222222222","status":"Open"}""")};
        var right=new[]{Row("""{"id":"11111111-1111-1111-1111-111111111111","displayName":"Allowed"}""")};
        var rel=new StudioRelationship("crm.accounts","accountId","CRM",["displayName"]);
        var unmatched=0;
        var joined=StudioJoin.Apply(left,right,rel,"id",default,true,_=>unmatched++);
        Assert.AreEqual(2,joined.Count);
        Assert.AreEqual(1,unmatched);
        Assert.AreEqual("Allowed",joined[0].GetProperty("CRM_displayName").GetString());
        Assert.IsFalse(joined[1].TryGetProperty("CRM_displayName",out _));
        Assert.ThrowsExactly<FormulaException>(()=>StudioJoin.Apply(left,[right[0],right[0]],rel,"id",default,true));
        var q=new StudioQuery("operations.cases",["CRM_displayName"],[new("Count","COUNT()")],Relations:["CRM"],JoinMode:"left");
        Assert.IsTrue(StudioCatalog.ValidShape(q));
        Assert.IsFalse(StudioCatalog.ValidShape(q with {JoinMode:"full"}));
        Assert.IsFalse(StudioCatalog.ValidShape(q with {Dimensions=[],Relations=[]}));
    }
}
