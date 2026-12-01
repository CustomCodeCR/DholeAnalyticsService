using System.Net.Http.Headers;
using System.Net.Http.Json;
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
        group.MapGet("/audiences",async (HttpContext h,IHttpClientFactory factory,IConfiguration config,CancellationToken ct)=>
            WorkspacePolicy.Owner(h.User) is not null?Results.Ok(await Memberships(h,factory,config,ct)):Results.Forbid());
        group.MapGet("/library",async (HttpContext h,IDashboardLibrary library,IHttpClientFactory factory,IConfiguration config,CancellationToken ct)=>
        {
            if(WorkspacePolicy.Owner(h.User) is not {} owner)return Results.Forbid();
            return Results.Ok(await library.ListAsync(owner,DashboardLibraryPolicy.Roles(h.User),ct,await Memberships(h,factory,config,ct)));
        });
        group.MapGet("/library/{id:guid}",async (Guid id,HttpContext h,IDashboardLibrary library,IHttpClientFactory factory,IConfiguration config,CancellationToken ct)=>
        {
            if(WorkspacePolicy.Owner(h.User) is not {} owner)return Results.Forbid();
            var item=await library.GetAsync(owner,DashboardLibraryPolicy.Roles(h.User),id,ct,await Memberships(h,factory,config,ct));
            return item is null||!item.Available?Results.NotFound():Results.Ok(item);
        });
        group.MapPost("/library",async (PublishDashboardRequest request,HttpContext h,IDashboardLibrary library,IHttpClientFactory factory,IConfiguration config,CancellationToken ct)=>
        {
            if(WorkspacePolicy.Owner(h.User) is not {} owner||!AnalyticsAuthorization.HasScope(h.User,"analytics.dashboard.share"))return Results.Forbid();
            var normalized=DashboardLibraryPolicy.Normalize(request);
            if(normalized is null)return Results.BadRequest();
            if(normalized.AudienceKind!="user"&&!AnalyticsAuthorization.HasScope(h.User,"analytics.dashboard.publish"))return Results.Forbid();
            if(normalized.AudienceKind is "team" or "department"&&!DashboardLibraryPolicy.CanPublishToOperations(normalized,await Memberships(h,factory,config,ct)))return Results.Forbid();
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
    // Operations remains the owner of current membership and company identity.
    // Unavailable owner never grants access; personal and role shares remain usable.
    private static async Task<OperationsAudience[]> Memberships(HttpContext h,IHttpClientFactory factory,IConfiguration config,CancellationToken ct)
    {
        if(!AnalyticsAuthorization.HasScope(h.User,"analytics.datasource.query")||!AnalyticsAuthorization.HasScope(h.User,"operations.case.read"))return [];
        if(!AuthenticationHeaderValue.TryParse(h.Request.Headers.Authorization.ToString(),out var authorization)||
            !authorization.Scheme.Equals("Bearer",StringComparison.OrdinalIgnoreCase)||string.IsNullOrWhiteSpace(authorization.Parameter))return [];
        if(!Uri.TryCreate(config["Analytics:SourceGatewayUrl"],UriKind.Absolute,out var gateway)||gateway.Scheme is not ("http" or "https")||
            !string.IsNullOrEmpty(gateway.UserInfo)||!string.IsNullOrEmpty(gateway.Query)||!string.IsNullOrEmpty(gateway.Fragment))return [];
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);deadline.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            using var request=new HttpRequestMessage(HttpMethod.Get,new Uri(gateway,"/api/operations/analytics/audiences"));request.Headers.Authorization=authorization;
            using var response=await factory.CreateClient("analytics-owner").SendAsync(request,deadline.Token);
            if(!response.IsSuccessStatusCode)return [];
            var items=await response.Content.ReadFromJsonAsync<OperationsAudience[]>(cancellationToken:deadline.Token);
            return (items??[]).Where(m=>m is not null&&DashboardLibraryPolicy.IsOperationsAudience(m.Kind,m.Key)&&m.Label is {Length:>0 and <=150})
                .DistinctBy(m=>(m.Kind,m.Key)).ToArray();
        }
        catch(HttpRequestException){return [];}
        catch(System.Text.Json.JsonException){return [];}
        catch(OperationCanceledException) when(!ct.IsCancellationRequested){return [];}
    }
}
