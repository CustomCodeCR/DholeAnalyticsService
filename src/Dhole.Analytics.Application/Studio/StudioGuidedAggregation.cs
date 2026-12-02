using System.Text.Json;
using Dhole.Analytics.Application.Formulas;

namespace Dhole.Analytics.Application.Studio;

/// <summary>
/// Incremental aggregation for authorized paginated or explicitly complete data, including approved many-to-one lookups. Aggregate leaves
/// retain sufficient statistics; scalar arithmetic is evaluated only after complete aggregation.
/// Exact distinct counts are budgeted. Median/percentile and lazy outer branches remain on the legacy path.
/// </summary>
public static class StudioGuidedAggregation
{
    public const int HardMaxRows=1_000_000;
    public const int MaxGroups=20_000;
    private const int MaxDistinctValues=200_000;
    private const int MaxLeaves=64;
    private const int MaxAccumulatorCells=200_000;
    private static readonly FormulaLimits Limits=new();
    private sealed record Leaf(string Op,string Key,string? Field,CompiledFormula? Argument,CompiledFormula? Condition,FormulaType Type);
    private sealed record MeasurePlan(Leaf[] Leaves,CompiledFormula Result);
    private sealed class DistinctBudget
    {
        private int used;
        public void Reserve(){if(++used>MaxDistinctValues)throw new FormulaException("studio.distinct-budget");}
    }
    private sealed class Accumulator
    {
        private decimal sum;
        private decimal? min,max;
        private int count;
        private HashSet<object>? distinct;
        public void Add(Leaf plan,IReadOnlyDictionary<string,object?> row,DistinctBudget budget,CancellationToken ct)
        {
            if(plan.Op=="COUNT"&&plan.Field is null&&plan.Argument is null){count++;return;}
            if(plan.Condition is not null&&plan.Condition.EvaluateRecord(row,ct) is not true)return;
            var value=plan.Field is not null?row.GetValueOrDefault(plan.Field):plan.Argument?.EvaluateRecord(row,ct);
            if(value is null)return;
            if(plan.Op=="COUNT"){count++;return;}
            if(plan.Op=="COUNT_IF"){if(value is true)count++;return;}
            if(plan.Op=="COUNT_DISTINCT")
            {
                distinct??=[];
                if(distinct.Add(value))budget.Reserve();
                return;
            }
            if(value is not decimal number)throw new FormulaException("studio.measure.number");
            count++;
            if(plan.Op is "SUM" or "SUM_IF" or "AVG" or "AVG_IF")sum+=number;
            if((plan.Op is "MIN" or "MIN_IF")&&(!min.HasValue||number<min.Value))min=number;
            if((plan.Op is "MAX" or "MAX_IF")&&(!max.HasValue||number>max.Value))max=number;
        }
        public decimal? Result(string op)=>op switch
        {
            "COUNT" or "COUNT_IF"=>count,
            "COUNT_DISTINCT"=>distinct?.Count??0,
            "SUM" or "SUM_IF"=>count==0?null:sum,
            "AVG" or "AVG_IF"=>count==0?null:sum/count,
            "MIN" or "MIN_IF"=>min,
            "MAX" or "MAX_IF"=>max,
            _=>throw new FormulaException("studio.query.invalid")
        };
    }
    private sealed record Group(string[] Labels,Accumulator[][] Values);

    private static MeasurePlan? Plan(StudioMeasure measure,IReadOnlyDictionary<string,FormulaType> registry)
    {
        // The original expression must pass the same authorization, type and unit checks as the interpreter.
        try
        {
            var original=FormulaEngine.Compile(measure.Expression,registry,FormulaMode.Aggregate);
            if(original.ResultType.Kind is not (FormulaKind.Number or FormulaKind.Null))return null;
            var expr=new FormulaParser(measure.Expression,Limits).Parse();
            var leaves=new List<Leaf>();
            Expr Rewrite(Expr node)
            {
                if(node is LiteralExpr)return node;
                if(node is UnaryExpr unary&&unary.Operator is "+" or "-")
                    return unary with {Operand=Rewrite(unary.Operand)};
                if(node is BinaryExpr binary&&binary.Operator is "+" or "-" or "*" or "/")
                    return binary with {Left=Rewrite(binary.Left),Right=Rewrite(binary.Right)};
                if(node is not CallExpr call)throw new FormulaException("studio.streaming.unsupported");
                if(call.Name is "SAFE_DIVIDE" or "ABS" or "ROUND")
                    return call with {Arguments=call.Arguments.Select(Rewrite).ToArray()};
                if(call.Name is not ("COUNT" or "COUNT_IF" or "COUNT_DISTINCT" or "SUM" or "SUM_IF" or "AVG" or "AVG_IF" or "MIN" or "MIN_IF" or "MAX" or "MAX_IF")||leaves.Count>=MaxLeaves)
                    throw new FormulaException("studio.streaming.unsupported");
                var type=FormulaEngine.CompileAst(call,registry,FormulaMode.Aggregate,Limits).ResultType;
                var argument=call.Arguments.FirstOrDefault();
                var field=argument is FieldExpr f?f.Key:null;
                var compiled=argument is not null&&field is null?FormulaEngine.CompileAst(argument,registry,FormulaMode.Record,Limits):null;
                var condition=(call.Name is "SUM_IF" or "AVG_IF" or "MIN_IF" or "MAX_IF")?FormulaEngine.CompileAst(call.Arguments[1],registry,FormulaMode.Record,Limits):null;
                var key="__aggregate"+leaves.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
                leaves.Add(new(call.Name,key,field,compiled,condition,type));
                return new FieldExpr(key);
            }
            var transformed=Rewrite(expr);
            var outputFields=leaves.ToDictionary(l=>l.Key,l=>l.Type,StringComparer.Ordinal);
            var result=FormulaEngine.CompileAst(transformed,outputFields,FormulaMode.Record,Limits);
            if(result.ResultType!=original.ResultType)return null;
            return new(leaves.ToArray(),result);
        }
        catch(FormulaException){return null;}
    }

    // CommercialRateReportEndpoints.ReadRowsAsync returns its complete authorized result,
    // not a hidden page. Other unpaginated sources remain bounded until their owners
    // certify an equivalent completeness contract. The HTTP response byte cap still applies.
    private static bool CompleteSource(StudioDataset dataset)=>
        dataset.Shape is "paged" or "pagedNumber"||
        dataset.Shape=="array"&&dataset.Path=="/api/pricing/rates/commercial-report"&&
        (dataset.Key=="pricing.quotes"||dataset.Key.StartsWith("pricing.sales.",StringComparison.Ordinal));

    private static MeasurePlan[]? Plans(StudioQuery q,StudioDataset dataset,StudioField[] fields)
    {
        var source=dataset.BaseDataset is null?dataset:StudioCatalog.Find(dataset.BaseDataset);
        if(!StudioCatalog.ValidShape(q)||source is null||!CompleteSource(source)||q.Dimensions.Any(k=>!fields.Any(f=>f.Key==k))||
            (q.Filters??[]).Any(filter=>!fields.Any(f=>f.Key==filter.Field)))return null;
        var registry=fields.ToDictionary(f=>f.Key,StudioCatalog.FormulaTypeFor,StringComparer.Ordinal);
        var plans=q.Measures.Select(m=>Plan(m,registry)).ToArray();
        if(plans.Any(p=>p is null)||plans.Sum(p=>p?.Leaves.Length??0)>MaxLeaves)return null;
        return plans.Select(p=>p!).ToArray();
    }

    public static bool Supports(StudioQuery q,StudioDataset dataset,StudioField[] fields)=>Plans(q,dataset,fields) is not null;

    public static async Task<StudioResult> ExecuteAsync(StudioQuery q,StudioDataset dataset,StudioField[] fields,
        IAsyncEnumerable<JsonElement> source,int maxRows,CancellationToken ct)
    {
        var plans=Plans(q,dataset,fields);
        if(plans is null||maxRows<1||maxRows>HardMaxRows)throw new FormulaException("studio.query.invalid");
        var allowed=fields.ToDictionary(f=>f.Key,StudioCatalog.FormulaTypeFor,StringComparer.Ordinal);
        var groups=new Dictionary<string,Group>(StringComparer.Ordinal);
        var budget=new DistinctBudget();
        var leaves=Math.Max(1,plans.Sum(p=>p.Leaves.Length));
        Group NewGroup(string[] labels)
        {
            if(groups.Count>=MaxGroups||(long)(groups.Count+1)*leaves>MaxAccumulatorCells)throw new FormulaException("studio.group-budget");
            return new(labels,plans.Select(p=>p.Leaves.Select(_=>new Accumulator()).ToArray()).ToArray());
        }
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
            if(!groups.TryGetValue(key,out var group))groups[key]=group=NewGroup(labels);
            for(var i=0;i<plans.Length;i++)
                for(var j=0;j<plans[i].Leaves.Length;j++)group.Values[i][j].Add(plans[i].Leaves[j],row,budget,ct);
            matched++;
        }
        decimal? Evaluate(MeasurePlan plan,Accumulator[] values)
        {
            var aggregates=new Dictionary<string,object?>(StringComparer.Ordinal);
            for(var i=0;i<plan.Leaves.Length;i++)aggregates.Add(plan.Leaves[i].Key,values[i].Result(plan.Leaves[i].Op));
            return (decimal?)plan.Result.EvaluateRecord(aggregates,ct);
        }
        var result=groups.Values.Select(g=>new StudioResultRow(string.Join(" / ",g.Labels),
            plans.Select((plan,i)=>Evaluate(plan,g.Values[i])).ToArray(),g.Labels)).ToArray();
        StudioWindows.Apply(q,result,ct);
        var ordered=q.Sort switch
        {
            "asc"=>result.OrderBy(x=>x.Values[0] is null).ThenBy(x=>x.Values[0]).ThenBy(x=>x.Label,StringComparer.Ordinal),
            "desc"=>result.OrderBy(x=>x.Values[0] is null).ThenByDescending(x=>x.Values[0]).ThenBy(x=>x.Label,StringComparer.Ordinal),
            _=>result.OrderBy(x=>x.Label,StringComparer.Ordinal)
        };
        return new(q.Measures.Select(m=>m.Label).ToArray(),plans.Select((plan,i)=>StudioWindows.ResultUnit(q.Measures[i].Window,plan.Result.ResultType.Unit)).ToArray(),
            ordered.Take(q.Limit).ToArray(),read,matched,result.Length>q.Limit);
    }
}
