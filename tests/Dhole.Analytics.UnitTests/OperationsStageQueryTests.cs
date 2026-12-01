using Dhole.Analytics.Application.Studio;
using Microsoft.VisualStudio.TestTools.UnitTesting;
[TestClass]
public sealed class OperationsStageQueryTests
{
    [TestMethod]
    public void OnlyApprovedOwnerOperationsArePushedDown()
    {
        var q=new StudioQuery("operations.stages",["departmentCode","month"],[new("Hours","SUM(duration_hours)")]);
        Assert.IsTrue(OperationsStageQuery.Supports(q));
        Assert.IsFalse(OperationsStageQuery.Supports(q with {Measures=[new("Median","MEDIAN(duration_hours)")]}));
        Assert.IsFalse(OperationsStageQuery.Supports(q with {Measures=[new("Hours","SUM(duration_hours)",Window:"rank")]}));
        Assert.IsFalse(OperationsStageQuery.Supports(q with {Dimensions=["week"]}));
        Assert.IsTrue(OperationsStageQuery.Supports(q with {Filters=[new("duration_hours","3","gte")]}));
        Assert.IsTrue(OperationsStageQuery.Supports(q with {Filters=[new("duration_hours","","isNull")]}));
        Assert.IsFalse(OperationsStageQuery.Supports(q with {Filters=[new("duration_hours","NaN","gt")]}));
        Assert.IsFalse(OperationsStageQuery.Supports(q with {Filters=[new("departmentCode","AP","contains")]}));
        var valid=new StudioResult(["Hours"],["h"],[new("APERTURAS / 2026-11",[15000m],["APERTURAS","2026-11"])],7000,6000,false);
        Assert.IsTrue(OperationsStageQuery.ValidResult(q,valid));
        Assert.IsFalse(OperationsStageQuery.ValidResult(q,valid with {MatchedRows=8000}));
    }
}
