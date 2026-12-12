using System.Globalization;

namespace Dhole.Analytics.Application.Studio;

// An allowlisted filter language; legacy filters preserve exact label equality.
public static class StudioFilterPolicy
{
    public static bool Valid(StudioFilter filter, StudioField field)
    {
        if (filter.Value is null || filter.Value.Length > 512) return false;
        var op = filter.Operator ?? "eq";
        if (op is "eq" or "ne") return true;
        if (op is "isNull" or "notNull") return filter.Value.Length == 0;
        if (op == "contains") return field.Type == "text" && filter.Value.Length > 0;
        if (op is not ("gt" or "gte" or "lt" or "lte")) return false;
        return field.Type switch
        {
            "number" => decimal.TryParse(filter.Value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out _),
            "date" => DateOnly.TryParseExact(filter.Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
            _ => false
        };
    }

    public static bool Matches(StudioFilter filter, object? value, Func<object?, string> label)
    {
        var op = filter.Operator ?? "eq";
        if (op == "isNull") return value is null;
        if (op == "notNull") return value is not null;
        if (op == "eq") return string.Equals(label(value), filter.Value, StringComparison.Ordinal);
        if (value is null) return false;
        if (op == "ne") return !string.Equals(label(value), filter.Value, StringComparison.Ordinal);
        if (op == "contains") return value is string text && text.Contains(filter.Value, StringComparison.OrdinalIgnoreCase);
        int comparison;
        if (value is decimal number && decimal.TryParse(filter.Value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var threshold))
            comparison = number.CompareTo(threshold);
        else if (value is DateTimeOffset && DateOnly.TryParseExact(filter.Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            comparison = string.CompareOrdinal(label(value), filter.Value);
        else return false;
        return op switch { "gt" => comparison > 0, "gte" => comparison >= 0, "lt" => comparison < 0, "lte" => comparison <= 0, _ => false };
    }
}
