using System.Security.Claims;
using CustomCodeFramework.Cqrs.Queries;
using Dhole.Analytics.Application.Formulas;

namespace Dhole.Analytics.Application.Preview;

public sealed record FormulaPreviewRequest(string Expression);
public sealed record FormulaPreviewResult(string Status, string? Value, string? Unit, string? ErrorCode, IReadOnlyList<string> Dependencies, bool SampleData = true);
public sealed record FormulaPreviewQuery(ClaimsPrincipal User, string Expression) : IQuery<FormulaPreviewResult>;

public sealed class FormulaPreviewHandler : IQueryHandler<FormulaPreviewQuery, FormulaPreviewResult>
{
    public Task<FormulaPreviewResult> HandleAsync(FormulaPreviewQuery query, CancellationToken cancellationToken = default)
    {
        if (!AnalyticsAuthorization.HasScope(query.User, "analytics.dashboard.view") ||
            !AnalyticsAuthorization.HasScope(query.User, "analytics.formula.create"))
            return Task.FromResult(new FormulaPreviewResult("forbidden", null, null, null, []));
        // Fixed synthetic rows; no access to company data, database or source APIs.
        IReadOnlyDictionary<string, FormulaType> fields = new Dictionary<string, FormulaType>(StringComparer.Ordinal)
        {
            ["sale_usd"] = new(FormulaKind.Number, "USD"),
            ["utility_usd"] = new(FormulaKind.Number, "USD"),
            ["status"] = FormulaType.Text
        };
        IReadOnlyList<IReadOnlyDictionary<string, object?>> rows =
        [
            new Dictionary<string, object?> { ["sale_usd"] = 100m, ["utility_usd"] = 50m, ["status"] = "HOLD" },
            new Dictionary<string, object?> { ["sale_usd"] = 300m, ["utility_usd"] = 50m, ["status"] = "DONE" }
        ];
        try
        {
            var compiled = FormulaEngine.Compile(query.Expression, fields, FormulaMode.Aggregate);
            var value = compiled.EvaluateAggregate(rows, cancellationToken);
            return Task.FromResult(new FormulaPreviewResult("ok", Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture),
                compiled.ResultType.Unit, null, compiled.Dependencies));
        }
        catch (FormulaException e)
        {
            return Task.FromResult(new FormulaPreviewResult("invalid", null, null, e.Code, []));
        }
    }
}
