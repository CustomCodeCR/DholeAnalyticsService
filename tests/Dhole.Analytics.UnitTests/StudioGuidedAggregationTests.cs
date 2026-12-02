using System.Text.Json;
using Dhole.Analytics.Application.Studio;
using Dhole.Analytics.Application.Formulas;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public sealed class StudioGuidedAggregationTests
{
    private static async IAsyncEnumerable<JsonElement> Rows(int count)
    {
        await Task.Yield();
        for(var i=0;i<count;i++)
            yield return JsonSerializer.SerializeToElement(new {id=i.ToString(),caseId="case",departmentCode=i%2==0?"A":"B",duration_hours=i%3==0?(decimal?)null:3m,startedAtUtc="2026-11-20T12:00:00Z"});
    }
    [TestMethod]
    public async Task StreamsOverLegacyLimitWithoutAveragingPageAverages()
    {
        var d=StudioCatalog.Find("operations.stages")!;
        var q=new StudioQuery(d.Key,[],[new("Count","COUNT()"),new("With duration","COUNT(duration_hours)"),new("Sum","SUM(duration_hours)"),new("Average","AVG(duration_hours)"),new("Min","MIN(duration_hours)"),new("Max","MAX(duration_hours)")]);
        var r=await StudioGuidedAggregation.ExecuteAsync(q,d,d.Fields,Rows(9000),10000,default);
        Assert.AreEqual(9000,r.SourceRows);
        Assert.AreEqual(9000,r.MatchedRows);
        CollectionAssert.AreEqual(new decimal?[]{9000m,6000m,18000m,3m,3m,3m},r.Rows.Single().Values);
        var grouped=await StudioGuidedAggregation.ExecuteAsync(q with {Dimensions=["departmentCode"],Limit=1},d,d.Fields,Rows(9000),10000,default);
        Assert.IsTrue(grouped.GroupsLimited);
        Assert.AreEqual(9000,grouped.MatchedRows);
        Assert.AreEqual(4500m,grouped.Rows[0].Values[0]);
    }
    [TestMethod]
    public async Task RejectsBudgetAndUnauthorizedFieldsAndComplexFormulas()
    {
        var d=StudioCatalog.Find("operations.stages")!;
        var q=new StudioQuery(d.Key,[],[new("Sum","SUM(duration_hours)")]);
        Assert.IsFalse(StudioGuidedAggregation.Supports(q,d,d.Fields.Where(f=>f.Key!="duration_hours").ToArray()));
        Assert.IsTrue(StudioGuidedAggregation.Supports(q with {Measures=[new("Distinct","COUNT_DISTINCT(caseId)")]},d,d.Fields));
        Assert.IsTrue(StudioGuidedAggregation.Supports(q with {Measures=[new("Custom","SUM(duration_hours)*2")]},d,d.Fields));
        Assert.IsFalse(StudioGuidedAggregation.Supports(q with {Measures=[new("Median","MEDIAN(duration_hours)") ]},d,d.Fields));
        Assert.IsFalse(StudioGuidedAggregation.Supports(q with {Measures=[new("Unknown","SUM(secret)") ]},d,d.Fields));
        var ex=await Assert.ThrowsExactlyAsync<FormulaException>(()=>StudioGuidedAggregation.ExecuteAsync(q,d,d.Fields,Rows(3),2,default));
        Assert.AreEqual("studio.source.row-limit",ex.Code);
    }
    [TestMethod]
    public async Task MatchesExistingEngineForSmallAuthorizedData()
    {
        var d=StudioCatalog.Find("operations.stages")!;
        var q=new StudioQuery(d.Key,["departmentCode"],[new("Count","COUNT()"),new("Average","AVG(duration_hours)")],Filters:[new("duration_hours","2","gt")]);
        var rows=new List<JsonElement>();await foreach(var row in Rows(100))rows.Add(row);
        var expected=StudioEngine.Execute(q,d,d.Fields,rows,default);
        var actual=await StudioGuidedAggregation.ExecuteAsync(q,d,d.Fields,Rows(100),100,default);
        Assert.AreEqual(JsonSerializer.Serialize(expected),JsonSerializer.Serialize(actual));
    }

    [TestMethod]
    public async Task CompoundsAndDistinctUseAllPagesAndPreserveNulls()
    {
        var d=StudioCatalog.Find("operations.stages")!;
        var q=new StudioQuery(d.Key,[],[new("Distinct","COUNT_DISTINCT(caseId)"),new("Conditional","COUNT_IF(departmentCode = 'A')"),new("Ratio","SAFE_DIVIDE(SUM(duration_hours),SUM(duration_hours))*100"),new("Conditional sum","SUM_IF(duration_hours,departmentCode = 'A')")]);
        var result=await StudioGuidedAggregation.ExecuteAsync(q,d,d.Fields,Rows(9000),10000,default);
        CollectionAssert.AreEqual(new decimal?[]{1m,4500m,100m,9000m},result.Rows[0].Values);
        var empty=await StudioGuidedAggregation.ExecuteAsync(q,d,d.Fields,Rows(0),10000,default);
        CollectionAssert.AreEqual(new decimal?[]{0m,0m,null,null},empty.Rows[0].Values);
        var small=new List<JsonElement>();await foreach(var row in Rows(101))small.Add(row);
        var actual=await StudioGuidedAggregation.ExecuteAsync(q,d,d.Fields,Rows(101),10000,default);
        Assert.AreEqual(JsonSerializer.Serialize(StudioEngine.Execute(q,d,d.Fields,small,default)),JsonSerializer.Serialize(actual));
    }

    private static async IAsyncEnumerable<JsonElement> CommercialRows(int count)
    {
        await Task.Yield();
        for(var i=0;i<count;i++)
            yield return JsonSerializer.SerializeToElement(new {id=i.ToString(),status=i%4==0?"Sent":"AcceptedByClient",currencyValue=i%2==0?"CRC":"USD",totalSaleAmount=100m,totalCostAmount=75m,totalUtilityAmount=25m,acceptedAtUtc="2026-11-20T12:00:00Z"});
    }
    [TestMethod]
    public async Task CompleteCommercialReportSupportsLargeWeightedMarginAndCurrencyIsolation()
    {
        var d=StudioCatalog.Find("pricing.sales.usd")!;
        var q=new StudioQuery(d.Key,[],[new("Sale","SUM(totalSaleAmount)"),new("Profit","SUM(totalUtilityAmount)"),new("Margin","SAFE_DIVIDE(SUM(totalUtilityAmount),SUM(totalSaleAmount))*100")]);
        var result=await StudioGuidedAggregation.ExecuteAsync(q,d,d.Fields,CommercialRows(12000),20000,default);
        Assert.AreEqual(12000,result.SourceRows);
        Assert.AreEqual(6000,result.MatchedRows);
        CollectionAssert.AreEqual(new decimal?[]{600000m,150000m,25m},result.Rows[0].Values);
        var unrelated=StudioCatalog.Find("operations.teams")!;
        Assert.IsFalse(StudioGuidedAggregation.Supports(new(unrelated.Key,[],[new("Count","COUNT()")]),unrelated,unrelated.Fields));
    }

    private static async IAsyncEnumerable<JsonElement> CaseRows(int count,Guid account)
    {
        await Task.Yield();
        for(var i=0;i<count;i++)
            yield return JsonSerializer.SerializeToElement(new {id=i.ToString(),accountId=i%2==0?account.ToString():null});
    }

    [TestMethod]
    public async Task AuthorizedManyToOneLookupStreamsBeyondLegacyLimitWithoutFanOut()
    {
        var account=Guid.NewGuid();
        var d=StudioCatalog.Find("operations.cases.crm")!;
        var relation=d.Relationships!.Single();
        var right=new[]{JsonSerializer.SerializeToElement(new {id=account.ToString(),displayName="Client A"})};
        var lookup=StudioJoin.CreateLookup(right,relation,"id",default);
        var q=new StudioQuery(d.Key,["CRM_displayName"],[new("Count","COUNT()")]);
        Assert.IsTrue(StudioGuidedAggregation.Supports(q,d,d.Fields));
        var missing=0;
        var inner=await StudioGuidedAggregation.ExecuteAsync(q,d,d.Fields,StudioJoin.ApplyStreaming(CaseRows(12000,account),[lookup],false,()=>missing++,default),15000,default);
        Assert.AreEqual(6000,missing);
        Assert.AreEqual(6000,inner.MatchedRows);
        Assert.AreEqual(6000m,inner.Rows.Single().Values[0]);
        missing=0;
        var left=await StudioGuidedAggregation.ExecuteAsync(q with {JoinMode="left"},d,d.Fields,StudioJoin.ApplyStreaming(CaseRows(12000,account),[lookup],true,()=>missing++,default),15000,default);
        Assert.AreEqual(6000,missing);
        Assert.AreEqual(12000,left.MatchedRows);
        Assert.AreEqual(2,left.Rows.Length);
        Assert.AreEqual(12000m,left.Rows.Sum(r=>r.Values[0]??0m));
        Assert.ThrowsExactly<FormulaException>(()=>StudioJoin.CreateLookup([right[0],right[0]],relation,"id",default));
    }

    [TestMethod]
    public async Task ConditionalStatisticsRemainExactAcrossPagesAndEmptyGroups()
    {
        var d=StudioCatalog.Find("operations.stages")!;
        var q=new StudioQuery(d.Key,[],[new("Average","AVG_IF(duration_hours,departmentCode = 'A')"),new("Min","MIN_IF(duration_hours,departmentCode = 'B')"),new("Max","MAX_IF(duration_hours,departmentCode = 'B')"),new("Empty","AVG_IF(duration_hours,departmentCode = 'C')")]);
        Assert.IsTrue(StudioGuidedAggregation.Supports(q,d,d.Fields));
        var result=await StudioGuidedAggregation.ExecuteAsync(q,d,d.Fields,Rows(9000),10000,default);
        CollectionAssert.AreEqual(new decimal?[]{3m,3m,3m,null},result.Rows.Single().Values);
        var small=new List<JsonElement>();await foreach(var row in Rows(101))small.Add(row);
        var incremental=await StudioGuidedAggregation.ExecuteAsync(q,d,d.Fields,Rows(101),101,default);
        Assert.AreEqual(JsonSerializer.Serialize(StudioEngine.Execute(q,d,d.Fields,small,default)),JsonSerializer.Serialize(incremental));
        Assert.IsFalse(StudioGuidedAggregation.Supports(q,d,d.Fields.Where(f=>f.Key!="departmentCode").ToArray()));
        Assert.IsFalse(StudioGuidedAggregation.Supports(q with {Measures=[new("Invalid","AVG_IF(duration_hours,duration_hours)")]},d,d.Fields));
    }

    [TestMethod]
    public async Task TypedConditionalThresholdsAndDatesMatchIncrementalAndLegacy()
    {
        var d=StudioCatalog.Find("operations.stages")!;
        var q=new StudioQuery(d.Key,[],[
            new("Duration","SUM_IF(duration_hours,duration_hours >= QUANTITY(2,'h'))"),
            new("Calendar","COUNT_IF(LOCAL_DATE(startedAtUtc) = DATE('2026-11-20'))")]);
        Assert.IsTrue(StudioGuidedAggregation.Supports(q,d,d.Fields));
        var large=await StudioGuidedAggregation.ExecuteAsync(q,d,d.Fields,Rows(9000),10000,default);
        CollectionAssert.AreEqual(new decimal?[]{18000m,9000m},large.Rows.Single().Values);
        var small=new List<JsonElement>();await foreach(var row in Rows(100))small.Add(row);
        var incremental=await StudioGuidedAggregation.ExecuteAsync(q,d,d.Fields,Rows(100),100,default);
        Assert.AreEqual(JsonSerializer.Serialize(StudioEngine.Execute(q,d,d.Fields,small,default)),JsonSerializer.Serialize(incremental));
    }
}
