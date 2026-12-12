using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using Dhole.Analytics.Contracts.Queries;

namespace Dhole.Analytics.Application.Queries;

// Created by a trusted server-side source-authorization adapter, never from request JSON.
// The initial path is explicitly report-wide within VERIFIED companies only.
// Per-seller access needs a separate, origin-approved row policy.
public sealed record VerifiedPricingAccess(ClaimsPrincipal User, IReadOnlyCollection<Guid> CompanyIds,
    IReadOnlyCollection<string> AllowedFields, bool SourcePolicyVerified);

public sealed record QueryLimits(int MaxRows = 500, int MaxOffset = 100000,
    int MaxDimensions = 12, int MaxMeasures = 20, int MaxFilterNodes = 100,
    int MaxFilterDepth = 10, int MaxValues = 100, int TimeoutSeconds = 15);
public sealed record QueryPlan(string Sql, IReadOnlyDictionary<string, object> Parameters,
    IReadOnlyList<string> Columns, int TimeoutSeconds);

public sealed class QueryValidationException(string code) : Exception(code)
{
    public string Code { get; } = code;
}

public static class PricingSalesQueryPlanner
{
    private enum Kind { Identifier, Decimal, Instant, LocalMonth }
    private sealed record Field(string Sql, Kind Type, bool Financial);
    private static readonly IReadOnlyDictionary<string, Field> Fields = new Dictionary<string, Field>(StringComparer.Ordinal)
    {
        ["company_id"] = new("company_id", Kind.Identifier, false),
        ["sale_id"] = new("sale_id", Kind.Identifier, false),
        ["accepted_option_id"] = new("accepted_option_id", Kind.Identifier, false),
        ["accepted_at"] = new("original_accepted_at_utc", Kind.Instant, false),
        ["updated_at"] = new("business_updated_at_utc", Kind.Instant, false),
        // Official Pricing monthly closing uses Costa Rica local time, UTC-6.
        ["accepted_month_cr"] = new("date_trunc('month', original_accepted_at_utc AT TIME ZONE 'America/Costa_Rica')", Kind.LocalMonth, false),
        ["accepted_day_cr"] = new("date_trunc('day', original_accepted_at_utc AT TIME ZONE 'America/Costa_Rica')", Kind.LocalMonth, false),
        ["accepted_week_cr"] = new("date_trunc('week', original_accepted_at_utc AT TIME ZONE 'America/Costa_Rica')", Kind.LocalMonth, false),
        ["accepted_quarter_cr"] = new("date_trunc('quarter', original_accepted_at_utc AT TIME ZONE 'America/Costa_Rica')", Kind.LocalMonth, false),
        ["accepted_year_cr"] = new("date_trunc('year', original_accepted_at_utc AT TIME ZONE 'America/Costa_Rica')", Kind.LocalMonth, false),
        ["sale_usd"] = new("sale_usd", Kind.Decimal, true),
        ["cost_usd"] = new("cost_usd", Kind.Decimal, true),
        ["utility_usd"] = new("utility_usd", Kind.Decimal, true),
        ["sale_crc"] = new("sale_crc", Kind.Decimal, true),
        ["cost_crc"] = new("cost_crc", Kind.Decimal, true),
        ["utility_crc"] = new("utility_crc", Kind.Decimal, true)
    };

    public static QueryPlan Build(AnalyticsQuery request, VerifiedPricingAccess access, QueryLimits? configuredLimits = null)
    {
        var limits = configuredLimits ?? new QueryLimits();
        if (!access.SourcePolicyVerified ||
            !AnalyticsAuthorization.HasScope(access.User, "analytics.datasource.query") ||
            !AnalyticsAuthorization.HasScope(access.User, "pricing.rate-request.view-all") ||
            access.CompanyIds.Count == 0 || access.CompanyIds.Any(id => id == Guid.Empty))
            throw new QueryValidationException("query.source.forbidden");
        if (request.ContractVersion != 1 || request.Dataset != "pricing.sales" || request.SchemaVersion != 1)
            throw new QueryValidationException("query.dataset.unsupported");
        if (request.AsOfUtc == DateTimeOffset.MinValue || request.KnownAtUtc == DateTimeOffset.MinValue ||
            request.KnownAtUtc is not null && request.AsOfUtc is null)
            throw new QueryValidationException("query.history.invalid");
        if (limits.MaxRows < 1 || limits.MaxOffset < 0 || limits.MaxDimensions < 0 || limits.MaxMeasures < 1 ||
            limits.MaxFilterNodes < 1 || limits.MaxFilterDepth < 1 || limits.MaxValues < 1 || limits.TimeoutSeconds < 1)
            throw new QueryValidationException("query.limits.invalid");
        if (request.Dimensions is null || request.Measures is null || request.Measures.Count == 0 ||
            request.Dimensions.Count > limits.MaxDimensions || request.Measures.Count > limits.MaxMeasures ||
            request.Limit < 1 || request.Limit > limits.MaxRows || request.Offset < 0 || request.Offset > limits.MaxOffset)
            throw new QueryValidationException("query.request.invalid");

        Field Resolve(string? key)
        {
            if (key is null || !Fields.TryGetValue(key, out var field) || !access.AllowedFields.Contains(key, StringComparer.Ordinal) ||
                (field.Financial && !AnalyticsAuthorization.HasScope(access.User, "pricing.cost.view")))
                throw new QueryValidationException("query.field.forbidden");
            return field;
        }
        static bool ValidKey(string? key) => key is { Length: > 0 and <= 64 } &&
            key.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');
        var parameters = new Dictionary<string, object>(StringComparer.Ordinal) { ["companies"] = access.CompanyIds.Distinct().ToArray() };
        string Bind(object value)
        {
            var key = "p" + parameters.Count.ToString(CultureInfo.InvariantCulture);
            parameters.Add(key, value);
            return "@" + key;
        }
        var select = new List<string>();
        var group = new List<string>();
        var columns = new List<string>();
        var aliases = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < request.Dimensions.Count; i++)
        {
            var key = request.Dimensions[i];
            var field = Resolve(key);
            if (field.Type == Kind.Decimal || !aliases.TryAdd(key, "d" + i))
                throw new QueryValidationException("query.dimension.invalid");
            columns.Add(key); group.Add(field.Sql); select.Add(field.Sql + " AS d" + i);
        }
        for (var i = 0; i < request.Measures.Count; i++)
        {
            var metric = request.Measures[i];
            if (metric is null || !ValidKey(metric.Key) || !aliases.TryAdd(metric.Key, "m" + i))
                throw new QueryValidationException("query.measure.invalid");
            var field = metric.Field is null ? null : Resolve(metric.Field);
            string expression = metric.Function switch
            {
                AggregateFunction.Count when field is null => "COUNT(*)",
                AggregateFunction.Count when field is not null => "COUNT(" + field.Sql + ")",
                AggregateFunction.DistinctCount when field is not null => "COUNT(DISTINCT " + field.Sql + ")",
                AggregateFunction.Sum when field?.Type == Kind.Decimal => "SUM(" + field.Sql + ")",
                AggregateFunction.Average when field?.Type == Kind.Decimal => "AVG(" + field.Sql + ")",
                AggregateFunction.Min when field?.Type == Kind.Decimal => "MIN(" + field.Sql + ")",
                AggregateFunction.Max when field?.Type == Kind.Decimal => "MAX(" + field.Sql + ")",
                _ => throw new QueryValidationException("query.aggregate.invalid")
            };
            columns.Add(metric.Key); select.Add(expression + " AS m" + i);
        }

        static object ReadValue(JsonElement value, Kind kind)
        {
            if (kind == Kind.Identifier && value.ValueKind == JsonValueKind.String &&
                value.TryGetGuid(out var id) && id != Guid.Empty) return id;
            if (kind == Kind.Decimal && value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var number)) return number;
            if (kind == Kind.Instant && value.ValueKind == JsonValueKind.String && value.GetString() is { } raw &&
                (raw.EndsWith("Z", StringComparison.OrdinalIgnoreCase) ||
                    (raw.Length >= 6 && (raw[^6] == '+' || raw[^6] == '-') && raw[^3] == ':')) &&
                DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out var instant))
                return instant.ToUniversalTime();
            throw new QueryValidationException("query.filter.type");
        }

        var nodes = 0;
        string CompileFilter(QueryFilter node, int depth)
        {
            if (node is null || ++nodes > limits.MaxFilterNodes || depth > limits.MaxFilterDepth)
                throw new QueryValidationException("query.filter.complexity");
            var children = node.Children ?? [];
            var values = node.Values ?? [];
            if (node.Operator is FilterOperator.And or FilterOperator.Or)
            {
                if (node.Field is not null || values.Count != 0 || children.Count < 2)
                    throw new QueryValidationException("query.filter.invalid");
                return "(" + string.Join(node.Operator == FilterOperator.And ? " AND " : " OR ",
                    children.Select(c => CompileFilter(c, depth + 1))) + ")";
            }
            if (children.Count != 0) throw new QueryValidationException("query.filter.invalid");
            var field = Resolve(node.Field);
            if (field.Type == Kind.LocalMonth) throw new QueryValidationException("query.filter.use-utc-instant");
            if (node.Operator is FilterOperator.IsNull or FilterOperator.IsNotNull)
            {
                if (values.Count != 0) throw new QueryValidationException("query.filter.invalid");
                return field.Sql + (node.Operator == FilterOperator.IsNull ? " IS NULL" : " IS NOT NULL");
            }
            if (values.Count == 0 || values.Count > limits.MaxValues) throw new QueryValidationException("query.filter.invalid");
            if (node.Operator == FilterOperator.In)
                return field.Sql + " IN (" + string.Join(", ", values.Select(v => Bind(ReadValue(v, field.Type)))) + ")";
            if (node.Operator == FilterOperator.Between)
            {
                if (values.Count != 2 || field.Type == Kind.Identifier) throw new QueryValidationException("query.filter.invalid");
                return "(" + field.Sql + " BETWEEN " + Bind(ReadValue(values[0], field.Type)) + " AND " +
                    Bind(ReadValue(values[1], field.Type)) + ")";
            }
            if (values.Count != 1) throw new QueryValidationException("query.filter.invalid");
            if (field.Type == Kind.Identifier && node.Operator is not (FilterOperator.Equal or FilterOperator.NotEqual))
                throw new QueryValidationException("query.filter.invalid");
            var op = node.Operator switch
            {
                FilterOperator.Equal => "=", FilterOperator.NotEqual => "<>",
                FilterOperator.Greater => ">", FilterOperator.GreaterOrEqual => ">=",
                FilterOperator.Less => "<", FilterOperator.LessOrEqual => "<=",
                _ => throw new QueryValidationException("query.filter.invalid")
            };
            return field.Sql + " " + op + " " + Bind(ReadValue(values[0], field.Type));
        }

        // Never trust company filters supplied in the request to establish access.
        var where = "is_reportable_sale = TRUE AND company_id = ANY(@companies)";
        if (request.Filter is not null) where += " AND (" + CompileFilter(request.Filter, 1) + ")";
        var orders = new List<string>();
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var order in request.Order ?? [])
        {
            if (order is null || order.Key is null || !aliases.TryGetValue(order.Key, out var alias) || !used.Add(order.Key))
                throw new QueryValidationException("query.order.invalid");
            orders.Add(alias + (order.Descending ? " DESC" : " ASC"));
        }
        // Stable paging for grouped results; add dimension tie breakers.
        foreach (var key in request.Dimensions)
            if (used.Add(key)) orders.Add(aliases[key] + " ASC");
        // Select the latest eligible revision BEFORE applying reportability or user filters.
        // Otherwise cancellations or changed fields could resurrect an obsolete sale.
        var source = "analytics.pricing_sales_current";
        if (request.AsOfUtc is { } asOf)
        {
            var historyWhere = "company_id = ANY(@companies) AND business_updated_at_utc <= " + Bind(asOf.ToUniversalTime());
            if (request.KnownAtUtc is { } knownAt)
                historyWhere += " AND ingested_at_utc <= " + Bind(knownAt.ToUniversalTime());
            source = "(SELECT DISTINCT ON (company_id, sale_id) * FROM analytics.pricing_sale_revisions WHERE " +
                historyWhere + " ORDER BY company_id, sale_id, aggregate_version DESC) AS historical_sales";
        }
        var sql = "SELECT " + string.Join(", ", select) + " FROM " + source + " WHERE " + where;
        if (group.Count > 0) sql += " GROUP BY " + string.Join(", ", group);
        if (orders.Count > 0) sql += " ORDER BY " + string.Join(", ", orders);
        sql += " LIMIT " + Bind(request.Limit) + " OFFSET " + Bind(request.Offset);
        return new(sql, parameters, columns, limits.TimeoutSeconds);
    }
}
