using System.Globalization;

namespace Dhole.Analytics.Application.Studio;

/// <summary>Typed, allowlisted comparisons. Legacy equality retains label semantics.</summary>
public static class StudioFilterRules
{
    private static readonly TimeSpan CrOffset=TimeSpan.FromHours(-6);
    private static bool Number(string value,out decimal result)=>decimal.TryParse(value,NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out result);
    private static bool Date(string value,out DateOnly result)=>DateOnly.TryParseExact(value,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out result);
    public static bool Valid(StudioFilter filter,StudioField field)
    {
        if(filter.Value is null||filter.Value.Length>512)return false;
        return filter.Op switch
        {
            null or "eq" or "neq"=>true,
            "isNull" or "notNull"=>filter.Value.Length==0,
            "contains" or "startsWith" or "endsWith"=>field.Type=="text"&&filter.Value.Length>0,
            "gt" or "gte" or "lt" or "lte"=>field.Type=="number"?Number(filter.Value,out _):field.Type=="date"&&Date(filter.Value,out _),
            _=>false
        };
    }
    public static bool Matches(StudioFilter filter,object? value,string label)
    {
        if(filter.Op is null or "eq")return string.Equals(label,filter.Value,StringComparison.Ordinal);
        if(filter.Op=="isNull")return value is null;
        if(filter.Op=="notNull")return value is not null;
        if(value is null)return false;
        if(filter.Op=="neq")return !string.Equals(label,filter.Value,StringComparison.Ordinal);
        if(filter.Op=="contains")return value is string text&&text.Contains(filter.Value,StringComparison.OrdinalIgnoreCase);
        if(filter.Op=="startsWith")return value is string start&&start.StartsWith(filter.Value,StringComparison.OrdinalIgnoreCase);
        if(filter.Op=="endsWith")return value is string end&&end.EndsWith(filter.Value,StringComparison.OrdinalIgnoreCase);
        int comparison;
        if(value is decimal n&&Number(filter.Value,out var expected))comparison=n.CompareTo(expected);
        else if(value is DateTimeOffset date&&Date(filter.Value,out var target))comparison=DateOnly.FromDateTime(date.ToOffset(CrOffset).DateTime).CompareTo(target);
        else return false;
        return filter.Op switch{"gt"=>comparison>0,"gte"=>comparison>=0,"lt"=>comparison<0,"lte"=>comparison<=0,_=>false};
    }
}
