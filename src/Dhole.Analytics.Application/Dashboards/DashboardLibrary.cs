using System.Security.Claims;
using System.Text.Json;
namespace Dhole.Analytics.Application.Dashboards;

public sealed record OperationsAudience(string Kind,string Key,string Label);
public sealed record WorkspaceRevision(long Revision,DateTimeOffset SavedAtUtc);
public sealed record SharedDashboard(Guid Id,Guid OwnerId,string AudienceKind,string Audience,DateTimeOffset PublishedAtUtc,DashboardLayout Dashboard,bool Live=false,bool Available=true,long? LayoutRevision=null);
public sealed record PublishDashboardRequest(Guid DashboardId,string AudienceKind,string Audience,bool Live=false);
public interface IDashboardLibrary
{
    Task<IReadOnlyList<WorkspaceRevision>> HistoryAsync(Guid owner,CancellationToken ct);
    Task<DashboardWorkspace?> RevisionAsync(Guid owner,long revision,CancellationToken ct);
    Task<IReadOnlyList<SharedDashboard>> ListAsync(Guid owner,string[] roles,CancellationToken ct,OperationsAudience[]? memberships=null);
    Task<SharedDashboard?> GetAsync(Guid owner,string[] roles,Guid id,CancellationToken ct,OperationsAudience[]? memberships=null);
    Task<SharedDashboard?> PublishAsync(Guid owner,PublishDashboardRequest request,CancellationToken ct);
    Task<bool> RevokeAsync(Guid owner,Guid id,CancellationToken ct);
}
public static class DashboardLibraryPolicy
{
    public static string[] Roles(ClaimsPrincipal user)=>user.Claims
        .Where(c=>c.Type is "role" or "roles" || c.Type==ClaimTypes.Role)
        .SelectMany(c=>c.Value.StartsWith('[')?ArrayRoles(c.Value):new[]{c.Value})
        .Where(x=>!string.IsNullOrWhiteSpace(x)&&x.Length<=120)
        .Select(x=>x.Trim().ToUpperInvariant()).Distinct(StringComparer.Ordinal).ToArray();
    private static string[] ArrayRoles(string raw)
    {
        try{return JsonSerializer.Deserialize<string[]>(raw)??[];}
        catch(JsonException){return [];}
    }
    public static PublishDashboardRequest? Normalize(PublishDashboardRequest? request)
    {
        if(request is null||request.DashboardId==Guid.Empty||string.IsNullOrWhiteSpace(request.Audience)||request.Audience.Length>120)return null;
        if(request.AudienceKind=="user"&&Guid.TryParse(request.Audience,out var id)&&id!=Guid.Empty)
            return request with {Audience=id.ToString()};
        if(request.AudienceKind=="role")return request with {Audience=request.Audience.Trim().ToUpperInvariant()};
        if(IsOperationsAudience(request.AudienceKind,request.Audience))return request;
        return null;
    }
    public static bool IsOperationsAudience(string kind,string key)
    {
        if(key is not {Length:>0 and <=120})return false;
        var parts=key.Split('/');
        if(parts.Length!=2||!Guid.TryParseExact(parts[0],"D",out var company)||company==Guid.Empty||parts[0]!=company.ToString())return false;
        if(kind=="team")return Guid.TryParseExact(parts[1],"D",out var team)&&team!=Guid.Empty&&parts[1]==team.ToString();
        return kind=="department"&&parts[1] is {Length:>0 and <=80}&&parts[1].All(c=>char.IsAsciiLetterUpper(c)||char.IsAsciiDigit(c)||c is '_' or '-');
    }
    public static bool CanPublishToOperations(PublishDashboardRequest request,OperationsAudience[] memberships)
        =>IsOperationsAudience(request.AudienceKind,request.Audience)&&memberships.Any(m=>m.Kind==request.AudienceKind&&m.Key==request.Audience);
    // Templates intentionally strip literal filters and titles; never publish data or cached results.
    // Only guided aggregate expressions over field identifiers may be shared; no arbitrary literals.
    public static DashboardLayout? Template(DashboardLayout dashboard)
    {
        if(!WorkspacePolicy.Valid(new([dashboard])))return null;
        return dashboard with {Widgets=dashboard.Widgets.Select(w=>w with {
            FilterGroup=null,FilterValue=null,Title=null,
            Query=w.Query is null?null:w.Query with {
                Filters=[],Measures=w.Query.Measures.Select(m=>Safe(m.Expression)
                    ? new Studio.StudioMeasure(m.Expression,m.Expression)
                    : new Studio.StudioMeasure("COUNT","COUNT()")).ToArray()
            }
        }).ToArray()};
    }
    // A live definition must remain safely publishable on every read. Never silently
    // replace a custom formula with COUNT or remove a filter that changes its meaning.
    public static DashboardLayout? LiveTemplate(DashboardLayout dashboard)
    {
        if(!WorkspacePolicy.Valid(new([dashboard]))||dashboard.Widgets.Any(w=>w.FilterValue is not null||
            w.Query is {} q&&((q.Filters?.Length??0)>0||q.Measures.Any(m=>!Safe(m.Expression)))))return null;
        return dashboard with {Widgets=dashboard.Widgets.Select(w=>w with {
            Title=null,Query=w.Query is null?null:w.Query with {
                Measures=w.Query.Measures.Select(m=>m with {Label=m.Expression}).ToArray()
            }
        }).ToArray()};
    }
    private static bool Safe(string expr)=>System.Text.RegularExpressions.Regex.IsMatch(expr,
        @"^(COUNT\(\)|(?:SUM|AVG|MIN|MAX|MEDIAN|COUNT|COUNT_DISTINCT)\([A-Za-z_][A-Za-z_0-9]*\))$",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));
}
