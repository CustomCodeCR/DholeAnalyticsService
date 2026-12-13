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
    public void TemporalDimensionsAndTypedFiltersPreserveLegacyQueries()
    {
        var d=StudioCatalog.Find("pricing.sales.usd")!;
        var rows=new[]{
            """{"id":"1","status":"AcceptedByClient","currencyValue":"USD","clientName":"ACME","totalSaleAmount":100,"acceptedAtUtc":"2026-12-01T03:00:00Z"}""",
            """{"id":"2","status":"AcceptedByClient","currencyValue":"USD","clientName":"Other","totalSaleAmount":25,"acceptedAtUtc":"2026-12-01T12:00:00Z"}"""
        }.Select(x=>JsonSerializer.Deserialize<JsonElement>(x)).ToArray();
        var q=new StudioQuery(d.Key,["year","quarter","week"],[new("Sale","SUM(totalSaleAmount)")],
            [new("totalSaleAmount","50","gte"),new("clientName","ac","contains")]);
        var result=StudioEngine.Execute(q,d,d.Fields,rows,default);
        Assert.AreEqual(1,result.MatchedRows);
        Assert.AreEqual("2026 / 2026-Q4 / 2026-11-30",result.Rows.Single().Label);
        Assert.AreEqual(100m,result.Rows.Single().Values[0]);
        Assert.IsFalse(StudioCatalog.ValidShape(q with { Filters=[new("clientName","10","gt")] }));
        Assert.IsFalse(StudioCatalog.ValidShape(q with { Filters=[new("totalSaleAmount","NaN","gte")] }));
        Assert.IsFalse(StudioCatalog.ValidShape(q with { Filters=[new("totalSaleAmount","0","unknown")] }));
        var legacy=StudioEngine.Execute(q with { Filters=[new("clientName","Other")] },d,d.Fields,rows,default);
        Assert.AreEqual(25m,legacy.Rows.Single().Values[0]);
        var missing=StudioEngine.Execute(q with { Filters=[new("validTo","","isNull")] },d,d.Fields,rows,default);
        Assert.AreEqual(2,missing.MatchedRows);
    }
    [TestMethod]
    public void FinancialFieldsNeedExplicitScope()
    {
        var d=StudioCatalog.Find("pricing.sales.usd")!;
        var u=new ClaimsPrincipal(new ClaimsIdentity([new Claim("scope","dhole.analytics.workspace.view dhole.analytics.studio.query.execute pricing.rate-request.view-all")],"jwt"));
        var fields=StudioCatalog.Fields(u,d,Dhole.Analytics.Application.AnalyticsEndpointScopes.StudioQuery);
        Assert.IsTrue(fields.Any(f=>f.Key=="totalSaleAmount"));
        Assert.IsFalse(fields.Any(f=>f.Key=="totalCostAmount"));
        var q=new StudioQuery(d.Key,[],[new("Cost","SUM(totalCostAmount)")]);
        Assert.ThrowsExactly<FormulaException>(()=>StudioEngine.Execute(q,d,fields,[],default));
    }
    [TestMethod]
    public void RejectUnknownDatasetAndUnboundedGroups()
    {
        Assert.IsFalse(StudioCatalog.ValidShape(new("http://example.com",[],[new("Count","COUNT()")])));
        Assert.IsFalse(StudioCatalog.ValidShape(new("operations.cases",["status","teamName","id","idtra"],[new("Count","COUNT()")])));
    }
}
