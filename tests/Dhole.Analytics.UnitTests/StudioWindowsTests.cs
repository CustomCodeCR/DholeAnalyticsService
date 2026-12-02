using Dhole.Analytics.Application.Studio;
using Microsoft.VisualStudio.TestTools.UnitTesting;
[TestClass]
public sealed class StudioWindowsTests
{
 [TestMethod] public void RankAndCumulativeUseOriginalValues()
 {
  var q=new StudioQuery("pricing.quotes",["month"],[new("Rank","COUNT()",Window:"rank"),new("YTD","COUNT()",Window:"ytd")]);
  Assert.IsTrue(StudioCatalog.ValidShape(q));
  var rows=new[]{new StudioResultRow("2026-02",[20,20],["2026-02"]),new StudioResultRow("2026-01",[10,10],["2026-01"]),new StudioResultRow("2027-01",[20,20],["2027-01"])};
  StudioWindows.Apply(q,rows,default);
  Assert.AreEqual(1m,rows[0].Values[0]);Assert.AreEqual(3m,rows[1].Values[0]);Assert.AreEqual(1m,rows[2].Values[0]);
  Assert.AreEqual(30m,rows[0].Values[1]);Assert.AreEqual(10m,rows[1].Values[1]);Assert.AreEqual(20m,rows[2].Values[1]);
 }
 [TestMethod] public void RejectNonAdditiveCumulative()
 {
  Assert.IsFalse(StudioCatalog.ValidShape(new("pricing.quotes",["month"],[new("Mean","AVG(containerQuantity)",Window:"ytd")])));
 }

 [TestMethod] public void DenseRankPercentAndRunningTotalUseCompleteGroups()
 {
  var q=new StudioQuery("pricing.quotes",["month"],[new("Rank","COUNT()",Window:"denseRank"),new("Share","COUNT()",Window:"percentTotal"),new("Cumulative","COUNT()",Window:"runningTotal")],Limit:1);
  Assert.IsTrue(StudioCatalog.ValidShape(q));
  var rows=new[]{new StudioResultRow("2026-02",[20,20,20],["2026-02"]),new StudioResultRow("2026-01",[10,10,10],["2026-01"]),new StudioResultRow("2027-01",[20,20,20],["2027-01"])};
  StudioWindows.Apply(q,rows,default);
  Assert.AreEqual(2m,rows[1].Values[0]);Assert.AreEqual(40m,rows[0].Values[1]);
  Assert.AreEqual(50m,rows[2].Values[2]);Assert.AreEqual("%",StudioWindows.ResultUnit("percentTotal","USD"));
  Assert.IsFalse(StudioCatalog.ValidShape(q with {Measures=[new("Mean","AVG(containerQuantity)",Window:"percentTotal")]}));
 }
}
