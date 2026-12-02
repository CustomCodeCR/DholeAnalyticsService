using System.Globalization;
namespace Dhole.Analytics.Application.Studio;

public static class StudioWindows
{
    public static string? ResultUnit(string? window,string? sourceUnit)=>window switch{"rank" or "denseRank"=>null,"percentTotal"=>"%",_=>sourceUnit};
    // Operates on the complete grouped result before sorting and top-N truncation.
    public static void Apply(StudioQuery query,StudioResultRow[] rows,CancellationToken ct)
    {
        for(var i=0;i<query.Measures.Length;i++)
        {
            var measure=query.Measures[i];
            if(measure.Window is null)continue;
            if(measure.Window is "rank" or "denseRank")
            {
                var sorted=rows.Where(r=>r.Values[i].HasValue).OrderByDescending(r=>r.Values[i]).ToArray();
                decimal? prior=null;decimal rank=0;
                for(var j=0;j<sorted.Length;j++){ct.ThrowIfCancellationRequested();var current=sorted[j].Values[i];if(current!=prior)rank=measure.Window=="denseRank"?rank+1:j+1;prior=current;sorted[j].Values[i]=rank;}
                continue;
            }
            if(measure.Window=="percentTotal")
            {
                var totalValue=rows.Where(r=>r.Values[i].HasValue).Sum(r=>r.Values[i]!.Value);
                foreach(var row in rows){ct.ThrowIfCancellationRequested();row.Values[i]=totalValue==0||row.Values[i] is not {} value?null:value/totalValue*100m;}
                continue;
            }
            var ordered=rows.Where(r=>Period(r.Dimensions?.FirstOrDefault(),query.Dimensions[0]) is not null).OrderBy(r=>r.Dimensions![0],StringComparer.Ordinal).ToArray();
            var original=ordered.Select(r=>r.Values[i]).ToArray();
            decimal total=0;string? period=null;
            for(var j=0;j<ordered.Length;j++)
            {
                ct.ThrowIfCancellationRequested();
                var day=Period(ordered[j].Dimensions![0],query.Dimensions[0])!.Value;
                switch(measure.Window)
                {
                    case "movingAverage":
                        var values=original.Skip(Math.Max(0,j-measure.WindowSize!.Value+1)).Take(Math.Min(j+1,measure.WindowSize.Value)).Where(v=>v.HasValue).Select(v=>v!.Value).ToArray();
                        ordered[j].Values[i]=values.Length==0?null:values.Average();break;
                    case "previous":
                        ordered[j].Values[i]=j==0?null:original[j-1];break;
                    case "runningTotal":
                        if(original[j] is {} running)total+=running;
                        ordered[j].Values[i]=original[j].HasValue?total:null;break;
                    case "ytd":
                    case "mtd":
                        var key=day.ToString(measure.Window=="ytd"?"yyyy":"yyyy-MM",CultureInfo.InvariantCulture);
                        if(key!=period){total=0;period=key;}
                        if(original[j] is {} value)total+=value;
                        ordered[j].Values[i]=original[j].HasValue?total:null;break;
                }
            }
            foreach(var row in rows.Where(r=>Period(r.Dimensions?.FirstOrDefault(),query.Dimensions[0]) is null))row.Values[i]=null;
        }
    }
    private static DateOnly? Period(string? value,string dimension)=>DateOnly.TryParseExact(dimension=="month"?value+"-01":value,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var date)?date:null;
}
