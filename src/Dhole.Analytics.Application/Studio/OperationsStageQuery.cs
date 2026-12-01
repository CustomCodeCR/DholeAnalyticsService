namespace Dhole.Analytics.Application.Studio;

/// <summary>Only these operations have an owner-side SQL execution contract.
/// Custom formulas continue through the bounded Studio engine; no silent fallback
/// on owner errors or partial data.</summary>
public static class OperationsStageQuery
{
    private static readonly string[] Dimensions=["id","caseId","idtra","departmentCode","status","caseStatus","modalityCode","apertureType","teamName","originCountryCode","destinationCountryCode","year","month","day"];
    private static readonly string[] Measures=["COUNT()","COUNT(id)","COUNT(caseId)","COUNT_DISTINCT(id)","COUNT_DISTINCT(caseId)",
        "COUNT(duration_hours)","SUM(duration_hours)","AVG(duration_hours)","MIN(duration_hours)","MAX(duration_hours)"];
    public static bool Supports(StudioQuery q)=>q.Dataset=="operations.stages"&&StudioCatalog.ValidShape(q)&&
        (q.Relations?.Length??0)==0&&q.Dimensions.All(Dimensions.Contains)&&q.Measures.All(m=>Measures.Contains(m.Expression)&&m.Window is null&&m.WindowSize is null)&&
        (q.Filters??[]).All(f=>f.Field=="duration_hours"?
            f.Op is "gt" or "gte" or "lt" or "lte" or "isNull" or "notNull":
            Dimensions.Contains(f.Field)&&(f.Op is null or "eq"));
    public static bool ValidResult(StudioQuery query,StudioResult result)=>result.Labels is not null&&result.Units is not null&&result.Rows is not null&&
        result.Labels.SequenceEqual(query.Measures.Select(m=>m.Label))&&result.Units.Length==query.Measures.Length&&
        result.Rows.Length<=query.Limit&&result.SourceRows>=0&&result.MatchedRows>=0&&result.MatchedRows<=result.SourceRows&&
        result.Rows.All(r=>r is not null&&r.Label is not null&&r.Values is not null&&r.Values.Length==query.Measures.Length&&r.Dimensions is not null&&r.Dimensions.Length==query.Dimensions.Length);
}
