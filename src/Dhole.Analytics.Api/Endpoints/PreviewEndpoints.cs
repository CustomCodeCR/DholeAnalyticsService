using CustomCodeFramework.Cqrs.Dispatching;
using Dhole.Analytics.Application;
using Dhole.Analytics.Application.Preview;

namespace Dhole.Analytics.Api.Endpoints;
internal static class PreviewEndpoints
{
    public static void MapPreviewEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/analytics/preview/formula", async (HttpContext http, IQueryDispatcher queries, FormulaPreviewRequest request, CancellationToken ct) =>
        {
            if (!AnalyticsAuthorization.HasScope(http.User, "analytics.dashboard.view") ||
                !AnalyticsAuthorization.HasScope(http.User, "analytics.formula.create"))
                return Results.Forbid();
            var result = await queries.DispatchAsync(new FormulaPreviewQuery(http.User, request.Expression), ct);
            return result.Status switch
            {
                "ok" => Results.Ok(result),
                "invalid" => Results.BadRequest(result),
                _ => Results.Forbid()
            };
        }).RequireAuthorization();
    }
}
