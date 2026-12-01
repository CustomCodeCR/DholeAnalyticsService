using Dhole.Analytics.Application.Formulas;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public sealed class FormulaEngineTests
{
    private static readonly Dictionary<string, FormulaType> Fields = new(StringComparer.Ordinal)
    {
        ["sale_usd"] = new(FormulaKind.Number, "USD"),
        ["utility_usd"] = new(FormulaKind.Number, "USD"),
        ["sale_crc"] = new(FormulaKind.Number, "CRC"),
        ["status"] = FormulaType.Text,
        ["start"] = FormulaType.Instant, ["end"] = FormulaType.Instant
    };
    private static IReadOnlyDictionary<string, object?> Row(decimal? sale, decimal? utility, string status = "HOLD") =>
        new Dictionary<string, object?> { ["sale_usd"] = sale, ["utility_usd"] = utility, ["status"] = status };

    [TestMethod]
    public void WeightedMarginUsesSumsRatherThanAverageOfPercentages()
    {
        var formula = FormulaEngine.Compile("SAFE_DIVIDE(SUM(utility_usd), SUM(sale_usd))*100", Fields, FormulaMode.Aggregate);
        Assert.AreEqual(FormulaType.Number, formula.ResultType);
        Assert.AreEqual(25m, formula.EvaluateAggregate([Row(100m, 50m), Row(300m, 50m)]));
        Assert.IsNull(formula.EvaluateAggregate([Row(0m, 0m)]));
        Assert.IsNull(formula.EvaluateAggregate([]));
        CollectionAssert.AreEqual(new[] { "sale_usd", "utility_usd" }, formula.Dependencies.ToArray());
    }

    [TestMethod]
    public void CurrencyMismatchAndUnavailableFieldsAreRejected()
    {
        Assert.ThrowsExactly<FormulaException>(() => FormulaEngine.Compile("sale_usd + sale_crc", Fields, FormulaMode.Record));
        Assert.ThrowsExactly<FormulaException>(() => FormulaEngine.Compile("SUM(hidden_salary)", Fields, FormulaMode.Aggregate));
        Assert.ThrowsExactly<FormulaException>(() => FormulaEngine.Compile("SUM(sale_usd) + sale_usd", Fields, FormulaMode.Aggregate));
        Assert.ThrowsExactly<FormulaException>(() => FormulaEngine.Compile("SUM(SUM(sale_usd))", Fields, FormulaMode.Aggregate));
        Assert.ThrowsExactly<FormulaException>(() => FormulaEngine.Compile("System.IO.File.ReadAllText('secret')", Fields, FormulaMode.Record));
        Assert.ThrowsExactly<FormulaException>(() => FormulaEngine.Compile("sale_usd; SELECT *", Fields, FormulaMode.Record));
    }

    [TestMethod]
    public void NullsLogicalConditionsAndStatisticsAreExplicit()
    {
        var count = FormulaEngine.Compile("COUNT_IF(status = 'HOLD' AND sale_usd > 0)", Fields, FormulaMode.Aggregate);
        Assert.AreEqual(1m, count.EvaluateAggregate([Row(1m, 1m), Row(null, null), Row(1m, 1m, "DONE")]));
        var median = FormulaEngine.Compile("MEDIAN(sale_usd)", Fields, FormulaMode.Aggregate);
        Assert.AreEqual(2.5m, median.EvaluateAggregate([Row(1m, 0m), Row(4m, 0m), Row(null, null)]));
        Assert.AreEqual(new FormulaType(FormulaKind.Number, "USD"), median.ResultType);
        var percentile = FormulaEngine.Compile("PERCENTILE(sale_usd, 0.75)", Fields, FormulaMode.Aggregate);
        Assert.AreEqual(3.25m, percentile.EvaluateAggregate([Row(1m, 0m), Row(4m, 0m)]));
        var conditional = FormulaEngine.Compile("IF(sale_usd = 0, 0, ROUND(utility_usd/sale_usd, 4))", Fields, FormulaMode.Record);
        Assert.AreEqual(0m, conditional.EvaluateRecord(Row(0m, 1m)));
        Assert.IsNull(conditional.EvaluateRecord(Row(null, 1m)));
        var division = FormulaEngine.Compile("utility_usd/sale_usd", Fields, FormulaMode.Record);
        Assert.ThrowsExactly<FormulaException>(() => division.EvaluateRecord(Row(0m, 1m)));
    }

    [TestMethod]
    public void DateDifferencePrecedenceAndBudgets()
    {
        var date = new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);
        var diff = FormulaEngine.Compile("DATEDIFF(start, end, 'minutes')", Fields, FormulaMode.Record);
        Assert.AreEqual(90m, diff.EvaluateRecord(new Dictionary<string, object?> { ["start"] = date, ["end"] = date.AddMinutes(90) }));
        var arithmetic = FormulaEngine.Compile("1+2*3", Fields, FormulaMode.Record);
        Assert.AreEqual(7m, arithmetic.EvaluateRecord(Row(0m, 0m)));
        Assert.ThrowsExactly<FormulaException>(() => FormulaEngine.Compile("1+2+3+4", Fields, FormulaMode.Record, new(MaxNodes: 3)));
        var budget = FormulaEngine.Compile("SUM(sale_usd)", Fields, FormulaMode.Aggregate, new(MaxRows: 1));
        Assert.ThrowsExactly<FormulaException>(() => budget.EvaluateAggregate([Row(1m, 0m), Row(2m, 0m)]));
    }

    [TestMethod]
    public void TypedThresholdsAndCostaRicaCalendarDaysPreserveUnitsAndNulls()
    {
        var threshold = FormulaEngine.Compile("SUM_IF(sale_usd,sale_usd >= QUANTITY(100,'USD'))", Fields, FormulaMode.Aggregate);
        Assert.AreEqual(150m, threshold.EvaluateAggregate([Row(99m,0m),Row(150m,0m),Row(null,null)]));
        var negative = FormulaEngine.Compile("sale_usd > QUANTITY(-10,'USD')", Fields, FormulaMode.Record);
        Assert.AreEqual(true, negative.EvaluateRecord(Row(-5m,0m)));
        Assert.ThrowsExactly<FormulaException>(() => FormulaEngine.Compile("sale_usd > QUANTITY(100,'CRC')", Fields, FormulaMode.Record));
        Assert.ThrowsExactly<FormulaException>(() => FormulaEngine.Compile("QUANTITY(sale_crc,'USD')", Fields, FormulaMode.Record));
        Assert.ThrowsExactly<FormulaException>(() => FormulaEngine.Compile("DATE('2026-02-30')", Fields, FormulaMode.Record));
        var day = FormulaEngine.Compile("LOCAL_DATE(start) = DATE('2026-12-01')", Fields, FormulaMode.Record);
        Assert.AreEqual(true, day.EvaluateRecord(new Dictionary<string,object?> { ["start"] = new DateTimeOffset(2026,12,2,5,59,0,TimeSpan.Zero) }));
        Assert.AreEqual(false, day.EvaluateRecord(new Dictionary<string,object?> { ["start"] = new DateTimeOffset(2026,12,2,6,0,0,TimeSpan.Zero) }));
        Assert.IsNull(day.EvaluateRecord(new Dictionary<string,object?> { ["start"] = null }));
    }
}
