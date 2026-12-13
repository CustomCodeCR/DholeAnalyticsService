using CustomCodeFramework.Cqrs.Dispatching;
using Dhole.Analytics.Application;
using Dhole.Analytics.Application.Catalog;

namespace Dhole.Analytics.Api.Endpoints;

internal static class CatalogEndpoints
{
    public static void MapCatalogEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/analytics").RequireAuthorization();
        group.MapGet("/datasets", async (HttpContext http, IQueryDispatcher queries, string? search, CancellationToken ct) =>
        {
            if (!AnalyticsAuthorization.HasScope(http.User, CatalogEndpointScopes.DatasetsView)) return Results.Forbid();
            var result = await queries.DispatchAsync(new GetCatalogQuery(http.User, search, Access: CatalogReadAccess.Datasets), ct);
            return Results.Ok(result.Datasets);
        });
        group.MapGet("/datasets/{key}/{schemaVersion:int}", async (HttpContext http, IQueryDispatcher queries,
            string key, int schemaVersion, CancellationToken ct) =>
        {
            if (!AnalyticsAuthorization.HasScope(http.User, CatalogEndpointScopes.DatasetDetail)) return Results.Forbid();
            var result = await queries.DispatchAsync(new GetCatalogQuery(http.User, null, key, schemaVersion, CatalogReadAccess.DatasetDetail), ct);
            return result.Datasets.SingleOrDefault() is { } dataset ? Results.Ok(dataset) : Results.NotFound();
        });
        group.MapGet("/metrics", async (HttpContext http, IQueryDispatcher queries, string? search, CancellationToken ct) =>
        {
            if (!AnalyticsAuthorization.HasScope(http.User, CatalogEndpointScopes.MetricsView)) return Results.Forbid();
            var result = await queries.DispatchAsync(new GetCatalogQuery(http.User, search, Access: CatalogReadAccess.Metrics), ct);
            return Results.Ok(result.Metrics);
        });
        var admin = group.MapGroup("/catalog/drafts");
        admin.MapGet("", async (HttpContext http, IQueryDispatcher queries, CancellationToken ct) =>
        {
            if (!AnalyticsAuthorization.HasScope(http.User, CatalogEndpointScopes.DraftView)) return Results.Forbid();
            var result = await queries.DispatchAsync(new GetCatalogDraftQuery(http.User), ct);
            return result is null ? Results.NotFound() : Results.Ok(result);
        });
        admin.MapGet("/{revision:long}", async (HttpContext http, IQueryDispatcher queries, long revision, CancellationToken ct) =>
        {
            if (!AnalyticsAuthorization.HasScope(http.User, CatalogEndpointScopes.DraftDetail)) return Results.Forbid();
            var result = await queries.DispatchAsync(new GetCatalogDraftQuery(http.User, revision), ct);
            return result is null ? Results.NotFound() : Results.Ok(result);
        });
        admin.MapPost("", async (HttpContext http, ICommandDispatcher commands, SaveCatalogDraftRequest request, CancellationToken ct) =>
        {
            if (!AnalyticsAuthorization.HasScope(http.User, CatalogEndpointScopes.DraftCreate)) return Results.Forbid();
            var result = await commands.DispatchAsync(new SaveCatalogDraftCommand(http.User, request), ct);
            return result.Status switch
            {
                "saved" => Results.Created($"/api/analytics/catalog/drafts/{result.Revision}", result),
                "conflict" => Results.Conflict(result),
                "invalid" => Results.BadRequest(result),
                _ => Results.Forbid()
            };
        });
    }
}
