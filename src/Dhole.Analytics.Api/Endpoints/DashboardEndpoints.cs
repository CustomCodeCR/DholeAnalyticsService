using CustomCodeFramework.Cqrs.Dispatching;
using Dhole.Analytics.Application.Dashboards;
namespace Dhole.Analytics.Api.Endpoints;
internal static class DashboardEndpoints
{
    public static void MapDashboardEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/analytics/workspace").RequireAuthorization();
        group.MapGet("", async (HttpContext http, IQueryDispatcher queries, CancellationToken ct) =>
        {
            var result = await queries.DispatchAsync(new GetWorkspaceQuery(http.User), ct);
            return result is null ? Results.Forbid() : Results.Ok(result);
        });
        group.MapPost("", async (HttpContext http, ICommandDispatcher commands, SaveWorkspaceRequest request, CancellationToken ct) =>
        {
            var result = await commands.DispatchAsync(new SaveWorkspaceCommand(http.User, request), ct);
            return result.Status switch
            {
                "saved" => Results.Ok(result.Workspace),
                "conflict" => Results.Conflict(),
                "invalid" => Results.BadRequest(),
                _ => Results.Forbid()
            };
        });
    }
}
