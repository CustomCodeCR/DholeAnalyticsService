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
            return WorkspaceResult(result);
        });
        group.MapPost("/dashboards/{dashboardId:guid}/duplicate", async (
            HttpContext http, ICommandDispatcher commands, Guid dashboardId, DuplicateWorkspaceItemRequest request,
            CancellationToken ct) =>
            WorkspaceResult(await commands.DispatchAsync(
                new DuplicateWorkspaceItemCommand(http.User, dashboardId, null, request), ct)));
        group.MapPost("/dashboards/{dashboardId:guid}/widgets/{widgetId:guid}/duplicate", async (
            HttpContext http, ICommandDispatcher commands, Guid dashboardId, Guid widgetId,
            DuplicateWorkspaceItemRequest request, CancellationToken ct) =>
            WorkspaceResult(await commands.DispatchAsync(
                new DuplicateWorkspaceItemCommand(http.User, dashboardId, widgetId, request), ct)));
    }

    private static IResult WorkspaceResult(SaveWorkspaceResult result) => result.Status switch
    {
        "saved" => Results.Ok(result.Workspace),
        "conflict" => Results.Conflict(),
        "invalid" => Results.BadRequest(),
        "missing" => Results.NotFound(),
        _ => Results.Forbid()
    };
}
