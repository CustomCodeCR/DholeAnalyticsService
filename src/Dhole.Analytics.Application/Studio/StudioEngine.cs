using System.Globalization;
using System.Text.Json;
using Dhole.Analytics.Application.Formulas;

namespace Dhole.Analytics.Application.Studio;

public sealed record StudioResultRow(string Label, decimal?[] Values, string[]? Dimensions = null);
public sealed record StudioResult(string[] Labels, string?[] Units, StudioResultRow[] Rows, int SourceRows, int MatchedRows, bool GroupsLimited, int? UnmatchedRows = null);
public static class StudioEngine
{
    public const int MaxRows = 5000;
    private static readonly TimeSpan CrOffset=TimeSpan.FromHours(-6);
    private static object? Read(JsonElement row,StudioField field)
    {
        if(!row.TryGetProperty(field.Key,out var value)||value.ValueKind==JsonValueKind.Null)return null;
        return field.Type switch
        {
            "number" => value.ValueKind==JsonValueKind.Number&&value.TryGetDecimal(out var d)?d:null,
            "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False?value.GetBoolean():null,
            "date" => value.ValueKind==JsonValueKind.String&&DateTimeOffset.TryParse(value.GetString(),CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal,out var date)?(value.GetString()!.Length==10?new DateTimeOffset(date.Date,CrOffset):date.ToUniversalTime()):null,
            _ => value.ValueKind==JsonValueKind.String?value.GetString():value.ValueKind==JsonValueKind.Number?value.GetRawText():null
        };
    }
    internal static string Label(object? value)=>value switch
    {
        null=>"—", DateTimeOffset date=>date.ToOffset(CrOffset).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),
        bool b=>b?"true":"false", IFormattable f=>f.ToString(null,CultureInfo.InvariantCulture),_=>value.ToString()??"—"
    };
    private static string Week(DateTimeOffset date)
    {
        var day=date.ToOffset(CrOffset).Date;
        return day.AddDays(-(((int)day.DayOfWeek+6)%7)).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
    }
    internal static Dictionary<string,object?>? PrepareRow(StudioQuery q,StudioDataset dataset,StudioField[] fields,IReadOnlyDictionary<string,FormulaType> allowed,JsonElement raw)
    {
        if(dataset.Currency is not null&&(!raw.TryGetProperty(dataset.CurrencyField!,out var currency)||
            currency.ValueKind!=JsonValueKind.String||!string.Equals(currency.GetString()?.Trim(),dataset.Currency,StringComparison.OrdinalIgnoreCase)))return null;
        if(dataset.AcceptedOnly&&(!raw.TryGetProperty("status",out var status)||status.ValueKind!=JsonValueKind.String||status.GetString()!="AcceptedByClient"))return null;
        var row=fields.ToDictionary(x=>x.Key,x=>Read(raw,x),StringComparer.Ordinal);
        var baseDate=row.GetValueOrDefault(dataset.DateField) as DateTimeOffset?;
        var local=baseDate?.ToOffset(CrOffset).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
        if(allowed.ContainsKey("day"))row["day"]=local;
        if(allowed.ContainsKey("month"))row["month"]=local?[..7];
        if(allowed.ContainsKey("year"))row["year"]=local?[..4];
        if(allowed.ContainsKey("quarter"))row["quarter"]=baseDate is { } dt?dt.ToOffset(CrOffset).Year+"-Q"+((dt.ToOffset(CrOffset).Month-1)/3+1):null;
        if(allowed.ContainsKey("week"))row["week"]=baseDate is { } wd?Week(wd):null;
        if(allowed.ContainsKey("activity_hours")&&row.GetValueOrDefault("scheduledStartAt") is DateTimeOffset activityStart&&
            row.GetValueOrDefault("scheduledEndAt") is DateTimeOffset activityEnd&&activityEnd>=activityStart)
            row["activity_hours"]=(decimal)(activityEnd-activityStart).TotalHours;
        if(allowed.ContainsKey("response_hours")&&row.GetValueOrDefault("requestedAtUtc") is DateTimeOffset start&&
            row.GetValueOrDefault("completedAtUtc") is DateTimeOffset finish&&finish>=start&&Equals(row.GetValueOrDefault("status"),"Completed"))
        {
            row["response_hours"]=(decimal)(finish-start).TotalHours;
            if(row.GetValueOrDefault("dueAtUtc") is DateTimeOffset due)row["within_sla"]=finish<=due;
        }
        if(allowed.ContainsKey("is_read"))
        {
            row["is_read"]=row.GetValueOrDefault("readAtUtc") is DateTimeOffset;
            if(row.GetValueOrDefault("createdAtUtc") is DateTimeOffset created&&row.GetValueOrDefault("readAtUtc") is DateTimeOffset read&&read>=created)
                row["read_hours"]=(decimal)(read-created).TotalHours;
        }
        if(allowed.ContainsKey("processing_hours")&&row.GetValueOrDefault("startedAt") is DateTimeOffset ps&&row.GetValueOrDefault("finishedAt") is DateTimeOffset pe&&pe>=ps)
            row["processing_hours"]=(decimal)(pe-ps).TotalHours;
        if(dataset.DateField.Length>0&&(q.From is not null||q.To is not null)&&(local is null||
            q.From is not null&&string.CompareOrdinal(local,q.From)<0||q.To is not null&&string.CompareOrdinal(local,q.To)>0))return null;
        if((q.Filters??[]).Any(f=>!StudioFilterRules.Matches(f,row.GetValueOrDefault(f.Field),Label(row.GetValueOrDefault(f.Field)))))return null;
        return row;
    }
    public static StudioResult Execute(StudioQuery q,StudioDataset dataset,StudioField[] fields,IReadOnlyList<JsonElement> source,CancellationToken ct)
    {
        if(!StudioCatalog.ValidShape(q)||source.Count>MaxRows)throw new FormulaException("studio.query.invalid");
        var allowed=fields.ToDictionary(x=>x.Key,StudioCatalog.FormulaTypeFor,StringComparer.Ordinal);
        if(q.Dimensions.Any(x=>!allowed.ContainsKey(x))||(q.Filters??[]).Any(f=>!allowed.ContainsKey(f.Field)))throw new FormulaException("studio.field.forbidden");
        var formulas=q.Measures.Select(m=>FormulaEngine.Compile(m.Expression,allowed,FormulaMode.Aggregate)).ToArray();
        if(formulas.Any(f=>f.ResultType.Kind!=FormulaKind.Number&&f.ResultType.Kind!=FormulaKind.Null))throw new FormulaException("studio.measure.number");
        var groups=new Dictionary<string,List<IReadOnlyDictionary<string,object?>>>(StringComparer.Ordinal);
        var matched=0;
        foreach(var raw in source)
        {
            ct.ThrowIfCancellationRequested();
            var row=PrepareRow(q,dataset,fields,allowed,raw);
            if(row is null)continue;
            var labels=q.Dimensions.Select(k=>Label(row.GetValueOrDefault(k))).ToArray();
            var key=JsonSerializer.Serialize(labels);
            if(!groups.TryGetValue(key,out var list))groups[key]=list=[];
            list.Add(row);matched++;
        }
        if(q.Dimensions.Length==0&&groups.Count==0)groups["[]"]=[];
        var result=groups.Select(g=>new StudioResultRow(string.Join(" / ",JsonSerializer.Deserialize<string[]>(g.Key)!),
            formulas.Select(f=>(decimal?)f.EvaluateAggregate(g.Value,ct)).ToArray(),JsonSerializer.Deserialize<string[]>(g.Key))).ToArray();
        StudioWindows.Apply(q,result,ct);
        result=q.Sort switch
        {
            "asc"=>result.OrderBy(x=>x.Values[0] is null).ThenBy(x=>x.Values[0]).ThenBy(x=>x.Label,StringComparer.Ordinal).ToArray(),
            "desc"=>result.OrderBy(x=>x.Values[0] is null).ThenByDescending(x=>x.Values[0]).ThenBy(x=>x.Label,StringComparer.Ordinal).ToArray(),
            _=>result.OrderBy(x=>x.Label,StringComparer.Ordinal).ToArray()
        };
        return new(q.Measures.Select(m=>m.Label).ToArray(),formulas.Select((f,i)=>StudioWindows.ResultUnit(q.Measures[i].Window,f.ResultType.Unit)).ToArray(),result.Take(q.Limit).ToArray(),source.Count,matched,result.Length>q.Limit);
    }
}
