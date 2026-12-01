using Dhole.Analytics.Application;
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
        group.MapGet("/history",async (HttpContext h,IDashboardLibrary library,CancellationToken ct)=>
            WorkspacePolicy.Owner(h.User) is {} owner?Results.Ok(await library.HistoryAsync(owner,ct)):Results.Forbid());
        group.MapGet("/history/{revision:long}",async (long revision,HttpContext h,IDashboardLibrary library,CancellationToken ct)=>
        {
            if(WorkspacePolicy.Owner(h.User) is not {} owner)return Results.Forbid();
            var item=await library.RevisionAsync(owner,revision,ct);return item is null?Results.NotFound():Results.Ok(item);
        });
        group.MapGet("/library",async (HttpContext h,IDashboardLibrary library,CancellationToken ct)=>
            WorkspacePolicy.Owner(h.User) is {} owner?Results.Ok(await library.ListAsync(owner,DashboardLibraryPolicy.Roles(h.User),ct)):Results.Forbid());
        group.MapGet("/library/{id:guid}",async (Guid id,HttpContext h,IDashboardLibrary library,CancellationToken ct)=>
        {
            if(WorkspacePolicy.Owner(h.User) is not {} owner)return Results.Forbid();
            var item=await library.GetAsync(owner,DashboardLibraryPolicy.Roles(h.User),id,ct);
            return item is null||!item.Available?Results.NotFound():Results.Ok(item);
        });
        group.MapPost("/library",async (PublishDashboardRequest request,HttpContext h,IDashboardLibrary library,CancellationToken ct)=>
        {
            if(WorkspacePolicy.Owner(h.User) is not {} owner||!AnalyticsAuthorization.HasScope(h.User,"analytics.dashboard.share"))return Results.Forbid();
            var normalized=DashboardLibraryPolicy.Normalize(request);
            if(normalized is null)return Results.BadRequest();
            if(normalized.AudienceKind=="role"&&!AnalyticsAuthorization.HasScope(h.User,"analytics.dashboard.publish"))return Results.Forbid();
            var result=await library.PublishAsync(owner,normalized,ct);return result is null?Results.BadRequest():Results.Ok(result);
        });
        group.MapDelete("/library/{id:guid}",async (Guid id,HttpContext h,IDashboardLibrary library,CancellationToken ct)=>
        {
            if(WorkspacePolicy.Owner(h.User) is not {} owner)return Results.Forbid();
            return await library.RevokeAsync(owner,id,ct)?Results.NoContent():Results.NotFound();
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
