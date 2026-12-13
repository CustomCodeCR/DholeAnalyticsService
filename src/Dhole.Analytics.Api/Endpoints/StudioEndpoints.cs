using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Dhole.Analytics.Application;
using Dhole.Analytics.Application.Formulas;
using Dhole.Analytics.Application.Studio;

namespace Dhole.Analytics.Api.Endpoints;

internal static class StudioEndpoints
{
    internal static void MapStudioEndpoints(this IEndpointRouteBuilder app)
    {
        var group=app.MapGroup("/api/analytics/studio").RequireAuthorization();
        group.MapGet("/datasets",(HttpContext h)=>!AnalyticsEndpointScopes.CanUseStudio(h.User, AnalyticsEndpointScopes.StudioDatasets)?Results.Forbid():Results.Ok(
            StudioCatalog.All.Where(d=>StudioCatalog.CanRead(h.User,d,AnalyticsEndpointScopes.StudioDatasets)).Select(d=>new {d.Key,d.Label,d.LabelEn,d.DateField,fields=StudioCatalog.Fields(h.User,d,AnalyticsEndpointScopes.StudioDatasets)})));
        group.MapPost("/query",QueryAsync);
    }
    private static async Task<IResult> QueryAsync(HttpContext h,StudioQuery q,IHttpClientFactory factory,IConfiguration config,CancellationToken ct)
    {
        if(!AnalyticsEndpointScopes.CanUseStudio(h.User, AnalyticsEndpointScopes.StudioQuery))return Results.Forbid();
        if(!StudioCatalog.ValidShape(q)||StudioCatalog.Find(q.Dataset) is not { } dataset)return Results.BadRequest(new {code="studio.query.invalid"});
        if(!StudioCatalog.CanRead(h.User,dataset,AnalyticsEndpointScopes.StudioQuery))return Results.Forbid();
        var fields=StudioCatalog.Fields(h.User,dataset,AnalyticsEndpointScopes.StudioQuery);
        if(q.Dimensions.Any(x=>!fields.Any(f=>f.Key==x))||(q.Filters??[]).Any(x=>!fields.Any(f=>f.Key==x.Field)))return Results.Forbid();
        // Formula authors must have the explicit scope; standard aggregations are available to every query user.
        if(!AnalyticsAuthorization.HasScope(h.User,"analytics.formula.create")&&q.Measures.Any(m=>!BasicExpression(m.Expression,fields)))return Results.Forbid();
        if(!AuthenticationHeaderValue.TryParse(h.Request.Headers.Authorization.ToString(),out var authorization)||
           !authorization.Scheme.Equals("Bearer",StringComparison.OrdinalIgnoreCase)||string.IsNullOrWhiteSpace(authorization.Parameter))return Results.Unauthorized();
        var address=config["Analytics:SourceGatewayUrl"];
        if(!Uri.TryCreate(address,UriKind.Absolute,out var gateway)||gateway.Scheme is not ("http" or "https")||
            !string.IsNullOrEmpty(gateway.UserInfo)||!string.IsNullOrEmpty(gateway.Query)||!string.IsNullOrEmpty(gateway.Fragment))
            return Results.Json(new {code="studio.source.unconfigured"},statusCode:503);
        try
        {
            // Compile before contacting sources; no client-supplied URLs, SQL, credentials or ACL.
            var registry=fields.ToDictionary(x=>x.Key,StudioCatalog.FormulaTypeFor,StringComparer.Ordinal);
            foreach(var m in q.Measures)FormulaEngine.Compile(m.Expression,registry,FormulaMode.Aggregate);
            using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromSeconds(20));
            var token=deadline.Token;
            var client=factory.CreateClient("analytics-owner");
            var rows=new List<JsonElement>();var seen=new HashSet<string>(StringComparer.Ordinal);int? total=null;
            for(var page=1;page<=StudioEngine.MaxRows;page++)
            {
                var path=dataset.Path+(dataset.Shape=="paged"?$"?page={page}&pageSize=100":"");
                using var request=new HttpRequestMessage(HttpMethod.Get,new Uri(gateway,path));
                request.Headers.Authorization=authorization;
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                using var response=await client.SendAsync(request,token);
                if(response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)return Results.Forbid();
                if(!response.IsSuccessStatusCode)return Results.Json(new {code="studio.source.unavailable"},statusCode:503);
                using var json=JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
                var root=Unwrap(json.RootElement);
                if(dataset.Shape=="paged")
                {
                    if(root.ValueKind!=JsonValueKind.Object||!root.TryGetProperty("total",out var t)||!t.TryGetInt32(out var count)||count<0||
                        !root.TryGetProperty("items",out var items)||items.ValueKind!=JsonValueKind.Array)return Results.Json(new {code="studio.source.contract"},statusCode:503);
                    if(count>StudioEngine.MaxRows)return Results.BadRequest(new {code="studio.source.row-limit"});
                    if(total is not null&&total!=count)return Results.Conflict(new {code="studio.source.changed"});
                    total=count;root=items;
                }
                else if(dataset.Shape!="array")
                {
                    if(root.ValueKind!=JsonValueKind.Object||!root.TryGetProperty(dataset.Shape,out var list))return Results.Json(new {code="studio.source.contract"},statusCode:503);
                    root=list;
                }
                else if(root.ValueKind==JsonValueKind.Object&&root.TryGetProperty("items",out var list))root=list;
                if(root.ValueKind!=JsonValueKind.Array)return Results.Json(new {code="studio.source.contract"},statusCode:503);
                var before=rows.Count;
                foreach(var row in root.EnumerateArray())
                {
                    if(row.ValueKind!=JsonValueKind.Object||!row.TryGetProperty(dataset.Identity,out var id)||id.ValueKind!=JsonValueKind.String||
                        string.IsNullOrWhiteSpace(id.GetString())||!seen.Add(id.GetString()!))return Results.Conflict(new {code="studio.source.changed"});
                    if(rows.Count>=StudioEngine.MaxRows)return Results.BadRequest(new {code="studio.source.row-limit"});
                    // Only selected authorized fields enter the calculation or survive the source response.
                    var safe=new Dictionary<string,JsonElement>(StringComparer.Ordinal);
                    foreach(var field in fields)if(row.TryGetProperty(field.Key,out var value))safe[field.Key]=value;
                    rows.Add(JsonSerializer.SerializeToElement(safe));
                }
                if(total is null||rows.Count==total)break;
                if(rows.Count==before||rows.Count>total)return Results.Conflict(new {code="studio.source.changed"});
            }
            if(total is not null&&rows.Count!=total)return Results.Conflict(new {code="studio.source.changed"});
            return Results.Ok(StudioEngine.Execute(q,dataset,fields,rows,token));
        }
        catch(FormulaException ex){return Results.BadRequest(new {code=ex.Code});}
        catch(OverflowException){return Results.BadRequest(new {code="studio.numeric.overflow"});}
        catch(OperationCanceledException) when(!ct.IsCancellationRequested){return Results.Json(new {code="studio.source.timeout"},statusCode:503);}
        catch(HttpRequestException){return Results.Json(new {code="studio.source.unavailable"},statusCode:503);}
        catch(JsonException){return Results.Json(new {code="studio.source.contract"},statusCode:503);}
    }
    private static JsonElement Unwrap(JsonElement root)
    {
        for(var i=0;i<4&&root.ValueKind==JsonValueKind.Object;i++)
        {
            if(root.TryGetProperty("data",out var next)||root.TryGetProperty("result",out next)||root.TryGetProperty("value",out next))root=next;
            else break;
        }
        return root;
    }
    private static bool BasicExpression(string expression,StudioField[] fields)
    {
        if(expression=="COUNT()")return true;
        return fields.Any(f=>expression==$"COUNT({f.Key})"||expression==$"COUNT_DISTINCT({f.Key})"||
            f.Type=="number"&&new[]{"SUM","AVG","MIN","MAX","MEDIAN"}.Any(op=>expression==$"{op}({f.Key})"));
    }
}
