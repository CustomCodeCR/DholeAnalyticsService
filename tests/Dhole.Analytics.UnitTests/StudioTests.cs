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
}
