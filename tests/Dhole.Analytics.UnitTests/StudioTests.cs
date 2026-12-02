using System.Security.Claims;
using System.Text.Json;
using Dhole.Analytics.Application.Studio;
using Dhole.Analytics.Application.Formulas;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public class StudioTests
{
    [TestMethod]
    public void GroupAndCalculateMultipleMeasuresWithoutMixingCurrency()
    {
        var d=StudioCatalog.Find("pricing.sales.usd")!;
        var fields=d.Fields;
        var rows=new[]{"{\"id\":\"1\",\"status\":\"AcceptedByClient\",\"currencyValue\":\"USD\",\"clientName\":\"A\",\"totalSaleAmount\":100,\"totalUtilityAmount\":20,\"acceptedAtUtc\":\"2026-12-01T03:00:00Z\"}",
            "{\"id\":\"2\",\"status\":\"AcceptedByClient\",\"currencyValue\":\"CRC\",\"clientName\":\"A\",\"totalSaleAmount\":5000,\"totalUtilityAmount\":1000}"}
            .Select(x=>JsonSerializer.Deserialize<JsonElement>(x)).ToArray();
        var q=new StudioQuery(d.Key,["clientName","month"],[new("Sale","SUM(totalSaleAmount)"),new("Margin","SAFE_DIVIDE(SUM(totalUtilityAmount),SUM(totalSaleAmount))*100")],From:"2026-11-01",To:"2026-11-30");
        var result=StudioEngine.Execute(q,d,fields,rows,default);
        Assert.AreEqual(1,result.MatchedRows);
        Assert.AreEqual("A / 2026-11",result.Rows.Single().Label);
        Assert.AreEqual(100m,result.Rows.Single().Values[0]);
        Assert.AreEqual(20m,result.Rows.Single().Values[1]);
    }
    [TestMethod]
    public void FinancialFieldsNeedExplicitScope()
    {
        var d=StudioCatalog.Find("pricing.sales.usd")!;
        var u=new ClaimsPrincipal(new ClaimsIdentity([new Claim("scope","analytics.datasource.query pricing.rate-request.view-all")],"jwt"));
        var fields=StudioCatalog.Fields(u,d);
        Assert.IsTrue(fields.Any(f=>f.Key=="totalSaleAmount"));
        Assert.IsFalse(fields.Any(f=>f.Key=="totalCostAmount"));
        var q=new StudioQuery(d.Key,[],[new("Cost","SUM(totalCostAmount)")]);
        Assert.ThrowsExactly<FormulaException>(()=>StudioEngine.Execute(q,d,fields,[],default));
    }
    [TestMethod]
    public void RejectUnknownDatasetAndUnboundedGroups()
    {
        Assert.IsFalse(StudioCatalog.ValidShape(new("http://example.com",[],[new("Count","COUNT()")])));
        Assert.IsFalse(StudioCatalog.ValidShape(new("operations.cases",["status","teamName","id","idtra","month","day","year"],[new("Count","COUNT()")])));
    }

    [TestMethod]
    public void TypedFiltersAreExactAndLegacyEqualityRemainsCompatible()
    {
        var d=StudioCatalog.Find("pricing.sales.usd")!;
        var rows=new[]{
            """{"id":"1","status":"AcceptedByClient","currencyValue":"USD","clientName":"Acme","totalSaleAmount":100,"acceptedAtUtc":"2026-11-10T12:00:00Z"}""",
            """{"id":"2","status":"AcceptedByClient","currencyValue":"USD","clientName":"ACME West","totalSaleAmount":250,"acceptedAtUtc":"2026-11-20T12:00:00Z"}""",
            """{"id":"3","status":"AcceptedByClient","currencyValue":"USD","totalSaleAmount":500}"""
        }.Select(x=>JsonSerializer.Deserialize<JsonElement>(x)).ToArray();
        var q=new StudioQuery(d.Key,[],[new("Count","COUNT()")],Filters:[new("clientName","acme","contains"),new("totalSaleAmount","150","gte"),new("acceptedAtUtc","2026-11-15","gte")]);
        Assert.AreEqual(1,StudioEngine.Execute(q,d,d.Fields,rows,default).MatchedRows);
        Assert.AreEqual(1,StudioEngine.Execute(q with {Filters=[new("clientName","Acme")]},d,d.Fields,rows,default).MatchedRows);
        Assert.AreEqual(1,StudioEngine.Execute(q with {Filters=[new("clientName","","isNull")]},d,d.Fields,rows,default).MatchedRows);
        Assert.IsFalse(StudioCatalog.ValidShape(q with {Filters=[new("clientName","10","gt")]}));
        Assert.IsFalse(StudioCatalog.ValidShape(q with {Filters=[new("totalSaleAmount","NaN","gte")]}));
        Assert.IsFalse(StudioCatalog.ValidShape(q with {Filters=[new("totalSaleAmount","1","unknown")]}));
        Assert.ThrowsExactly<FormulaException>(()=>StudioEngine.Execute(q with {Filters=[new("totalCostAmount","0","gt")]},d,d.Fields.Where(x=>x.Key!="totalCostAmount").ToArray(),rows,default));
    }

    [TestMethod]
    public void AdditionalOwnerDatasetsUseExplicitScopesAndSafeFields()
    {
        var cases=new[]{
            (Key:"agent.definitions",Scope:"agent.definitions.view",Path:"/api/agents/definitions",Shape:"array",Forbidden:"configurationJson"),
            (Key:"agent.schedules",Scope:"agent.schedules.view",Path:"/api/agents/schedules",Shape:"array",Forbidden:"inputJson"),
            (Key:"content.campaigns",Scope:"cms.campaigns.view",Path:"/api/content/campaigns",Shape:"array",Forbidden:"settingsJson"),
            (Key:"reports.templates",Scope:"reports.templates.view",Path:"/api/reports/templates",Shape:"pagedNumber",Forbidden:"htmlContent")
        };
        foreach(var item in cases)
        {
            var d=StudioCatalog.Find(item.Key)!;
            var denied=new ClaimsPrincipal(new ClaimsIdentity([new Claim("scope","analytics.datasource.query")],"jwt"));
            var granted=new ClaimsPrincipal(new ClaimsIdentity([new Claim("scope","analytics.datasource.query "+item.Scope)],"jwt"));
            Assert.AreEqual(item.Path,d.Path);
            Assert.AreEqual(item.Shape,d.Shape);
            Assert.IsFalse(StudioCatalog.CanRead(denied,d));
            Assert.IsTrue(StudioCatalog.CanRead(granted,d));
            Assert.IsFalse(StudioCatalog.Fields(granted,d).Any(f=>f.Key==item.Forbidden));
            Assert.IsFalse(StudioCatalog.Fields(granted,d).Any(f=>f.Key=="credentialId"));
            Assert.IsFalse(StudioCatalog.ValidShape(new(d.Key,[item.Forbidden],[new("Count","COUNT()")])));
        }
    }

    [TestMethod]
    public void ScheduleMeasuresUseRealTypedFieldsWithoutCredentialData()
    {
        var d=StudioCatalog.Find("agent.schedules")!;
        var rows=new[]{
            """{"id":"1","scheduleType":"Interval","intervalMinutes":15,"isActive":true}""",
            """{"id":"2","scheduleType":"Interval","intervalMinutes":45,"isActive":true}"""
        }.Select(x=>JsonSerializer.Deserialize<JsonElement>(x)).ToArray();
        var q=new StudioQuery(d.Key,["scheduleType"],[new("Count","COUNT()"),new("Interval","AVG(intervalMinutes)")]);
        var result=StudioEngine.Execute(q,d,d.Fields,rows,default);
        Assert.AreEqual(2,result.MatchedRows);
        Assert.AreEqual(30m,result.Rows.Single().Values[1]);
    }

    [TestMethod]
    public void CreditDatasetsRequireFinanceScopesAndIsolateCurrencies()
    {
        var u=new ClaimsPrincipal(new ClaimsIdentity([new Claim("scope","analytics.datasource.query crm.credit.read")],"jwt"));
        var ordinary=new ClaimsPrincipal(new ClaimsIdentity([new Claim("scope","analytics.datasource.query crm.account.read-all")],"jwt"));
        var d=StudioCatalog.Find("crm.credit.usd")!;
        Assert.IsTrue(StudioCatalog.CanRead(u,d));
        Assert.IsFalse(StudioCatalog.CanRead(ordinary,d));
        Assert.IsFalse(StudioCatalog.CanRead(u,StudioCatalog.Find("crm.creditContracts")!));
        Assert.AreEqual("currency=USD",d.FixedQuery);
        Assert.AreEqual("USD",d.Fields.Single(x=>x.Key=="creditLimit").Unit);
        Assert.IsFalse(d.Fields.Any(x=>x.Key is "paymentConditions" or "balance" or "receivables"));
        var rows=new[]{
            """{"id":"1","currencyCode":"USD","creditLimit":100}""",
            """{"id":"2","currencyCode":"CRC","creditLimit":9000}"""
        }.Select(x=>JsonSerializer.Deserialize<JsonElement>(x)).ToArray();
        var result=StudioEngine.Execute(new(d.Key,[],[new("Limit","SUM(creditLimit)")]),d,d.Fields,rows,default);
        Assert.AreEqual(1,result.MatchedRows);
        Assert.AreEqual(100m,result.Rows.Single().Values[0]);
    }
}
