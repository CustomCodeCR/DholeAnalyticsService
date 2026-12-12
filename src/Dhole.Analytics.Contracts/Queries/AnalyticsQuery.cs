using System.Text.Json;

namespace Dhole.Analytics.Contracts.Queries;

public enum AggregateFunction { Count, DistinctCount, Sum, Average, Min, Max }
public enum FilterOperator { And, Or, Equal, NotEqual, Greater, GreaterOrEqual, Less, LessOrEqual, In, Between, IsNull, IsNotNull }
public sealed record QueryMeasure(string Key, string? Field, AggregateFunction Function);
public sealed record QueryFilter(FilterOperator Operator, string? Field = null,
    IReadOnlyList<JsonElement>? Values = null, IReadOnlyList<QueryFilter>? Children = null);
public sealed record QueryOrder(string Key, bool Descending = false);
public sealed record AnalyticsQuery(int ContractVersion, string Dataset, int SchemaVersion,
    IReadOnlyList<string> Dimensions, IReadOnlyList<QueryMeasure> Measures, QueryFilter? Filter = null,
    IReadOnlyList<QueryOrder>? Order = null, int Limit = 100, int Offset = 0, DateTimeOffset? AsOfUtc = null, DateTimeOffset? KnownAtUtc = null);
public sealed record QueryResult(IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<object?>> Rows);
