using System.Runtime.CompilerServices;
using System.Net.Http.Json;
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
        group.MapGet("/datasets",(HttpContext h)=>!Allowed(h)?Results.Forbid():Results.Ok(
            StudioCatalog.All.Where(d=>StudioCatalog.CanRead(h.User,d)).Select(d=>new {d.Key,d.Label,d.LabelEn,d.DateField,fields=StudioCatalog.Fields(h.User,d),relations=StudioCatalog.RelationOptions(d).Select(r=>new {key=r.Prefix,label=StudioCatalog.Find(r.Dataset)!.Label,labelEn=StudioCatalog.Find(r.Dataset)!.LabelEn,fields=StudioCatalog.RelationFields(h.User,d,r)}).Where(r=>r.fields.Length>0)})));
        group.MapPost("/query",QueryAsync);
    }
    private static bool Allowed(HttpContext h)=>AnalyticsAuthorization.HasScope(h.User,"analytics.dashboard.view")&&AnalyticsAuthorization.HasScope(h.User,"analytics.datasource.query");
    private static async Task<IResult> QueryAsync(HttpContext h,StudioQuery q,IHttpClientFactory factory,IConfiguration config,CancellationToken ct)
    {
        if(!Allowed(h))return Results.Forbid();
        if(!StudioCatalog.ValidShape(q)||StudioCatalog.Resolve(q) is not { } dataset)return Results.BadRequest(new {code="studio.query.invalid"});
        if(!StudioCatalog.CanRead(h.User,dataset))return Results.Forbid();
        var fields=StudioCatalog.Fields(h.User,dataset);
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
            if(OperationsStageQuery.Supports(q))return Results.Ok(await QueryOperationsStages(client,gateway,authorization,q,token));
            var source=dataset.BaseDataset is null?dataset:StudioCatalog.Find(dataset.BaseDataset)!;
            if(StudioGuidedAggregation.Supports(q,dataset,fields))
            {
                var maxRows=Math.Clamp(config.GetValue("Analytics:GuidedMaxRows",100000),StudioEngine.MaxRows,StudioGuidedAggregation.HardMaxRows);
                var baseFields=StudioCatalog.Fields(h.User,source);
                var lookups=new List<StudioJoin.Lookup>();
                var lookupRows=0;
                foreach(var relation in dataset.Relationships??[])
                {
                    var target=StudioCatalog.Find(relation.Dataset)!;
                    var targetFields=StudioCatalog.Fields(h.User,target);
                    if(!targetFields.Any(f=>f.Key==target.Identity)||!baseFields.Any(f=>f.Key==relation.ForeignKey)||relation.Fields.Any(k=>!targetFields.Any(f=>f.Key==k)))return Results.Forbid();
                    // Reference indexes are independently bounded; the fact stream may be much larger.
                    var right=await LoadRows(target,targetFields,client,gateway,authorization,token,maxRows:20000);
                    lookupRows+=right.Count;
                    if(lookupRows>40000)throw new FormulaException("studio.relationship.budget");
                    lookups.Add(StudioJoin.CreateLookup(right,relation,target.Identity,token));
                }
                IAsyncEnumerable<JsonElement> stream=StreamRows(source,baseFields,client,gateway,authorization,token,q,maxRows);
                var missing=0;
                if(lookups.Count>0)stream=StudioJoin.ApplyStreaming(stream,lookups,q.JoinMode=="left",()=>missing++,token);
                var aggregated=await StudioGuidedAggregation.ExecuteAsync(q,dataset,fields,stream,maxRows,token);
                return Results.Ok(aggregated with {UnmatchedRows=lookups.Count>0?missing:null});
            }
            IReadOnlyList<JsonElement> rows=await LoadRows(source,StudioCatalog.Fields(h.User,source),client,gateway,authorization,token,q);
            var baseCount=rows.Count;
            var preserve=q.JoinMode=="left";
            var unmatched=new HashSet<string>(StringComparer.Ordinal);
            foreach(var relation in dataset.Relationships??[])
            {
                var target=StudioCatalog.Find(relation.Dataset)!;
                var targetFields=StudioCatalog.Fields(h.User,target);
                if(!targetFields.Any(f=>f.Key==target.Identity)||!StudioCatalog.Fields(h.User,source).Any(f=>f.Key==relation.ForeignKey)||relation.Fields.Any(k=>!targetFields.Any(f=>f.Key==k)))return Results.Forbid();
                var right=await LoadRows(target,targetFields,client,gateway,authorization,token);
                rows=StudioJoin.Apply(rows,right,relation,target.Identity,token,preserve,preserve?row=>
                {
                    if(!row.TryGetProperty(source.Identity,out var id)||id.ValueKind!=JsonValueKind.String||string.IsNullOrWhiteSpace(id.GetString()))
                        throw new FormulaException("studio.relationship.cardinality");
                    unmatched.Add(id.GetString()!);
                }:null);
            }
            var result=StudioEngine.Execute(q,dataset,fields,rows,token);
            return Results.Ok(result with {UnmatchedRows=dataset.Relationships is {Length:>0}?(preserve?unmatched.Count:baseCount-rows.Count):null});
        }
        catch(SourceException ex){return ex.Status==403?Results.Forbid():Results.Json(new {code=ex.Code},statusCode:ex.Status);}
        catch(FormulaException ex){return Results.BadRequest(new {code=ex.Code});}
        catch(OverflowException){return Results.BadRequest(new {code="studio.numeric.overflow"});}
        catch(OperationCanceledException) when(!ct.IsCancellationRequested){return Results.Json(new {code="studio.source.timeout"},statusCode:503);}
        catch(HttpRequestException){return Results.Json(new {code="studio.source.unavailable"},statusCode:503);}
        catch(JsonException){return Results.Json(new {code="studio.source.contract"},statusCode:503);}
    }
    private static async Task<StudioResult> QueryOperationsStages(HttpClient client,Uri gateway,AuthenticationHeaderValue authorization,StudioQuery q,CancellationToken token)
    {
        using var request=new HttpRequestMessage(HttpMethod.Post,new Uri(gateway,"/api/operations/analytics/stages/aggregate"));
        request.Headers.Authorization=authorization;
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Content=JsonContent.Create(q);
        using var response=await client.SendAsync(request,token);
        if(response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)throw new SourceException(403,"studio.source.forbidden");
        if(!response.IsSuccessStatusCode)throw new SourceException(503,"studio.source.unavailable");
        var result=await response.Content.ReadFromJsonAsync<StudioResult>(cancellationToken:token);
        if(result is null||!OperationsStageQuery.ValidResult(q,result))throw new SourceException(503,"studio.source.contract");
        return result;
    }
    private sealed class SourceException(int status,string code):Exception(code)
    {
        public int Status {get;}=status;
        public string Code {get;}=code;
    }
    private static async Task<IReadOnlyList<JsonElement>> LoadRows(StudioDataset dataset,StudioField[] fields,HttpClient client,Uri gateway,
        AuthenticationHeaderValue authorization,CancellationToken token,StudioQuery? query=null,int maxRows=StudioEngine.MaxRows)
    {
        var rows=new List<JsonElement>();
        await foreach(var row in StreamRows(dataset,fields,client,gateway,authorization,token,query,maxRows))
            rows.Add(row);
        return rows;
    }
    private static async IAsyncEnumerable<JsonElement> StreamRows(StudioDataset dataset,StudioField[] fields,HttpClient client,Uri gateway,
        AuthenticationHeaderValue authorization,[EnumeratorCancellation] CancellationToken token,StudioQuery? query,int maxRows)
    {
            var read=0;var seen=new HashSet<string>(StringComparer.Ordinal);int? total=null;
            for(var page=1;page<=maxRows;page++)
            {
                var paged=dataset.Shape is "paged" or "pagedNumber";
                var parameters=new List<string>();
                if(paged)parameters.Add($"{(dataset.Shape=="pagedNumber"?"pageNumber":"page")}={page}&pageSize=100");
                if(dataset.FixedQuery is not null)parameters.Add(dataset.FixedQuery);
                parameters.AddRange(DateParameters(dataset,query));
                var path=dataset.Path+(parameters.Count>0?"?"+string.Join("&",parameters):"");
                using var request=new HttpRequestMessage(HttpMethod.Get,new Uri(gateway,path));
                request.Headers.Authorization=authorization;
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                using var response=await client.SendAsync(request,token);
                if(response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)throw new SourceException(403,"studio.source.forbidden");
                if(!response.IsSuccessStatusCode)throw new SourceException(503,"studio.source.unavailable");
                using var json=JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
                var root=Unwrap(json.RootElement);
                var envelope=root;
                if(paged)
                {
                    if(root.ValueKind!=JsonValueKind.Object||!(root.TryGetProperty("total",out var t)||root.TryGetProperty("totalCount",out t))||!t.TryGetInt32(out var count)||count<0||
                        !root.TryGetProperty("items",out var items)||items.ValueKind!=JsonValueKind.Array)throw new SourceException(503,"studio.source.contract");
                    if(count>maxRows)throw new SourceException(400,"studio.source.row-limit");
                    if(total is not null&&total!=count)throw new SourceException(409,"studio.source.changed");
                    total=count;root=items;
                }
                else if(dataset.Shape!="array")
                {
                    if(root.ValueKind!=JsonValueKind.Object||!root.TryGetProperty(dataset.Shape,out var list))throw new SourceException(503,"studio.source.contract");
                    root=list;
                }
                else if(root.ValueKind==JsonValueKind.Object&&root.TryGetProperty("items",out var list))root=list;
                if(root.ValueKind!=JsonValueKind.Array)throw new SourceException(503,"studio.source.contract");
                var before=read;
                foreach(var row in root.EnumerateArray())
                {
                    if(row.ValueKind!=JsonValueKind.Object||!row.TryGetProperty(dataset.Identity,out var id)||id.ValueKind!=JsonValueKind.String||
                        string.IsNullOrWhiteSpace(id.GetString())||!seen.Add(id.GetString()!))throw new SourceException(409,"studio.source.changed");
                    if(read>=maxRows)throw new SourceException(400,"studio.source.row-limit");
                    // Only selected authorized fields enter the calculation or survive the source response.
                    var safe=new Dictionary<string,JsonElement>(StringComparer.Ordinal);
                    foreach(var field in fields)if(TryReadField(row,field,out var value))safe[field.Key]=value;
                    EnrichOwnerFields(dataset,envelope,row,safe);
                    read++;yield return JsonSerializer.SerializeToElement(safe);
                }
                if(total is null||read==total)break;
                if(read==before||read>total)throw new SourceException(409,"studio.source.changed");
            }
            if(total is not null&&read!=total)throw new SourceException(409,"studio.source.changed");
    }
    private static IEnumerable<string> DateParameters(StudioDataset dataset,StudioQuery? query)
    {
        if(query is null||dataset.DateQuery is null)yield break;
        if(dataset.DateQuery=="commercial-approved")
        {
            yield return "dateType=approved";
            if(query.From is not null)yield return "fromDate="+Uri.EscapeDataString(query.From);
            if(query.To is not null)yield return "toDate="+Uri.EscapeDataString(query.To);
            yield break;
        }
        var keys=dataset.DateQuery is "audit" or "operations-stages"?("fromUtc","toUtc"):("dateFromUtc","dateToUtc");
        if(query.From is not null)yield return keys.Item1+"="+Uri.EscapeDataString(query.From+"T06:00:00Z");
        if(query.To is not null&&DateOnly.TryParseExact(query.To,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out var end)&&end<DateOnly.MaxValue)
            yield return keys.Item2+"="+Uri.EscapeDataString(end.AddDays(1).ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture)+"T05:59:59.9999999Z");
    }
    private static void EnrichOwnerFields(StudioDataset dataset,JsonElement envelope,JsonElement row,Dictionary<string,JsonElement> safe)
    {
        if(dataset.Key=="operations.cases"&&envelope.ValueKind==JsonValueKind.Object)
        {
            if(row.TryGetProperty("id",out var id)&&envelope.TryGetProperty("clientNames",out var names)&&names.ValueKind==JsonValueKind.Object&&names.TryGetProperty(id.GetString()!,out var name)&&name.ValueKind==JsonValueKind.String)safe["clientName"]=name;
            if(row.TryGetProperty("assignedUserId",out var person)&&person.ValueKind==JsonValueKind.String&&envelope.TryGetProperty("people",out var people)&&people.ValueKind==JsonValueKind.Object&&people.TryGetProperty(person.GetString()!,out var label)&&label.ValueKind==JsonValueKind.String)safe["assignedUserName"]=label;
        }
        if(dataset.Key=="operations.teams"&&row.TryGetProperty("members",out var members)&&members.ValueKind==JsonValueKind.Array)
        {
            var list=members.EnumerateArray().Where(m=>m.ValueKind==JsonValueKind.Object).ToArray();
            safe["memberCount"]=JsonSerializer.SerializeToElement(list.Length);
            safe["availableMembers"]=JsonSerializer.SerializeToElement(list.Count(m=>m.TryGetProperty("isAvailable",out var a)&&a.ValueKind==JsonValueKind.True));
            safe["supervisorCount"]=JsonSerializer.SerializeToElement(list.Count(m=>m.TryGetProperty("isSupervisor",out var a)&&a.ValueKind==JsonValueKind.True));
            safe["capacityPoints"]=JsonSerializer.SerializeToElement(list.Sum(m=>m.TryGetProperty("capacityPoints",out var a)&&a.TryGetDecimal(out var points)?points:0m));
        }
    }
    private static bool TryReadField(JsonElement row,StudioField field,out JsonElement value)
    {
        value=row;
        foreach(var part in (field.SourcePath??field.Key).Split('.'))
        {
            if(value.ValueKind!=JsonValueKind.Object||!value.TryGetProperty(part,out var next)){value=default;return false;}
            value=next;
        }
        return value.ValueKind is JsonValueKind.String or JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False or JsonValueKind.Null;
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
