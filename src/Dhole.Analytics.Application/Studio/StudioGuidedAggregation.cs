using System.Text.Json;
using Dhole.Analytics.Application.Formulas;

namespace Dhole.Analytics.Application.Studio;

/// <summary>
/// Exact incremental aggregation for authorized, single-source, paginated guided queries.
/// Averages retain sum and count, never averages of pages. No partial response on budget or source failure.
/// </summary>
public static class StudioGuidedAggregation
{
    public const int HardMaxRows=1_000_000;
    public const int MaxGroups=20_000;
    private sealed record MeasurePlan(string Op,string? Field,string? Unit);
    private sealed class Accumulator
    {
        private decimal sum;
        private decimal? min,max;
        private int count;
        public void Add(MeasurePlan plan, IReadOnlyDictionary<string,object?> row)
        {
            if(plan.Op=="COUNT"&&plan.Field is null){count++;return;}
            if(plan.Field is null||!row.TryGetValue(plan.Field,out var value)||value is null)return;
            if(plan.Op=="COUNT"){count++;return;}
            if(value is not decimal number)throw new FormulaException("studio.measure.number");
            count++;
            if(plan.Op is "SUM" or "AVG")sum+=number;
            if(plan.Op=="MIN"&&(!min.HasValue||number<min.Value))min=number;
            if(plan.Op=="MAX"&&(!max.HasValue||number>max.Value))max=number;
        }
        public decimal? Result(string op)=>op switch
        {
            "COUNT"=>count,
            "SUM"=>count==0?null:sum,
            "AVG"=>count==0?null:sum/count,
            "MIN"=>min,
            "MAX"=>max,
            _=>throw new FormulaException("studio.query.invalid")
        };
    }
    private sealed record Group(string[] Labels,Accumulator[] Values);
    private static MeasurePlan? Plan(StudioMeasure measure,StudioField[] fields)
    {
        if(measure.Expression=="COUNT()")return new("COUNT",null,null);
        var expression=measure.Expression;
        var open=expression.IndexOf('(');
        if(open<=0||!expression.EndsWith(')'))return null;
        var op=expression[..open];
        if(op is not ("COUNT" or "SUM" or "AVG" or "MIN" or "MAX"))return null;
        var key=expression[(open+1)..^1];
        var field=fields.FirstOrDefault(f=>f.Key==key);
        if(field is null||op!="COUNT"&&field.Type!="number")return null;
        return new(op,key,op=="COUNT"?null:field.Unit);
    }
    public static bool Supports(StudioQuery q,StudioDataset dataset,StudioField[] fields)=>
        StudioCatalog.ValidShape(q)&&dataset.BaseDataset is null&&(dataset.Relationships?.Length??0)==0&&
        dataset.Shape is "paged" or "pagedNumber"&&
        q.Dimensions.All(k=>fields.Any(f=>f.Key==k))&&(q.Filters??[]).All(filter=>fields.Any(f=>f.Key==filter.Field))&&
        q.Measures.All(m=>Plan(m,fields) is not null);

    public static async Task<StudioResult> ExecuteAsync(StudioQuery q,StudioDataset dataset,StudioField[] fields,
        IAsyncEnumerable<JsonElement> source,int maxRows,CancellationToken ct)
    {
        if(!Supports(q,dataset,fields)||maxRows<1||maxRows>HardMaxRows)throw new FormulaException("studio.query.invalid");
        var plans=q.Measures.Select(m=>Plan(m,fields)!).ToArray();
        var allowed=fields.ToDictionary(f=>f.Key,StudioCatalog.FormulaTypeFor,StringComparer.Ordinal);
        var groups=new Dictionary<string,Group>(StringComparer.Ordinal);
        Group NewGroup(string[] labels)=>new(labels,plans.Select(_=>new Accumulator()).ToArray());
        if(q.Dimensions.Length==0)groups["[]"]=NewGroup([]);
        var read=0;var matched=0;
        await foreach(var raw in source.WithCancellation(ct))
        {
            ct.ThrowIfCancellationRequested();
            if(++read>maxRows)throw new FormulaException("studio.source.row-limit");
            var row=StudioEngine.PrepareRow(q,dataset,fields,allowed,raw);
            if(row is null)continue;
            var labels=q.Dimensions.Select(k=>StudioEngine.Label(row.GetValueOrDefault(k))).ToArray();
            var key=JsonSerializer.Serialize(labels);
            if(!groups.TryGetValue(key,out var group))
            {
                if(groups.Count>=MaxGroups)throw new FormulaException("studio.group-budget");
                groups[key]=group=NewGroup(labels);
            }
            for(var i=0;i<plans.Length;i++)group.Values[i].Add(plans[i],row);
            matched++;
        }
        var result=groups.Values.Select(g=>new StudioResultRow(string.Join(" / ",g.Labels),
            plans.Select((plan,i)=>g.Values[i].Result(plan.Op)).ToArray(),g.Labels)).ToArray();
        StudioWindows.Apply(q,result,ct);
        var ordered=q.Sort switch
        {
            "asc"=>result.OrderBy(x=>x.Values[0] is null).ThenBy(x=>x.Values[0]).ThenBy(x=>x.Label,StringComparer.Ordinal),
            "desc"=>result.OrderBy(x=>x.Values[0] is null).ThenByDescending(x=>x.Values[0]).ThenBy(x=>x.Label,StringComparer.Ordinal),
            _=>result.OrderBy(x=>x.Label,StringComparer.Ordinal)
        };
        return new(q.Measures.Select(m=>m.Label).ToArray(),plans.Select((plan,i)=>q.Measures[i].Window=="rank"?null:plan.Unit).ToArray(),
            ordered.Take(q.Limit).ToArray(),read,matched,result.Length>q.Limit);
    }
}
