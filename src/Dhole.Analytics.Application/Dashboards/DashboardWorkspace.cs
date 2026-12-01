using System.Security.Claims;
using Dhole.Analytics.Application.Studio;
using CustomCodeFramework.Cqrs.Commands;
using CustomCodeFramework.Cqrs.Queries;

namespace Dhole.Analytics.Application.Dashboards;

public sealed record DashboardWidget(Guid Id, string Metric, string Kind, string Group, string Size, string? Title,
    string? FilterGroup = null, string? FilterValue = null, string? Sort = null, int? Limit = null, StudioQuery? Query = null, decimal? Goal = null, string? GoalDirection = null);
public sealed record DashboardLayout(Guid Id, string Name, string? From, string? To, IReadOnlyList<DashboardWidget> Widgets);
public sealed record WorkspaceDocument(IReadOnlyList<DashboardLayout> Dashboards, Guid? HomeDashboardId = null);
public sealed record DashboardWorkspace(long Revision, WorkspaceDocument Document);
public sealed record SaveWorkspaceRequest(long ExpectedRevision, WorkspaceDocument Document);
public sealed record SaveWorkspaceResult(string Status, DashboardWorkspace? Workspace);
public interface IDashboardWorkspaceStore
{
    Task<DashboardWorkspace> ReadAsync(Guid owner, CancellationToken ct);
    Task<DashboardWorkspace?> SaveAsync(Guid owner, long revision, WorkspaceDocument document, CancellationToken ct);
}
public static class WorkspacePolicy
{
    public static Guid? Owner(ClaimsPrincipal user)
    {
        if (!AnalyticsAuthorization.HasScope(user, "analytics.dashboard.view")) return null;
        var raw = user.FindFirst("user_id")?.Value ?? user.FindFirst("userId")?.Value ??
            user.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? user.FindFirst("sub")?.Value;
        return Guid.TryParse(raw, out var id) && id != Guid.Empty ? id : null;
    }
    private static readonly HashSet<string> Metrics = new(StringComparer.Ordinal)
    {
        "pricing.sales.count", "pricing.sales.usd", "pricing.sales.crc", "pricing.profit.usd", "pricing.profit.crc",
        "pricing.margin.usd", "pricing.margin.crc", "pricing.cost.usd", "pricing.cost.crc",
        "pricing.quotes.count", "pricing.quotes.accepted", "pricing.quotes.sent", "pricing.quotes.rejected",
        "pricing.quotes.conversion", "pricing.sales.containers",
        "pricing.requests.total", "pricing.requests.completed", "pricing.requests.open", "pricing.requests.overdue",
        "pricing.requests.average", "pricing.requests.median", "pricing.requests.sla", "pricing.requests.modifications",
        "pricing.pending.total", "pricing.pending.receipt", "pricing.pending.client", "pricing.pending.expired",
        "operations.total", "operations.manual", "operations.automatic", "operations.awaiting",
        "crm.accounts", "crm.leads", "crm.opportunities", "crm.activities", "srm.suppliers", "srm.evaluations", "srm.contracts"
    };
    private static bool GroupAllowed(string metric, string group)
    {
        if (group == "none") return true;
        if (!metric.StartsWith("pricing.", StringComparison.Ordinal)) return false;
        if (group is "month" or "week" or "day" or "seller" or "mode" or "client" or "status") return true;
        if (metric.StartsWith("pricing.requests.", StringComparison.Ordinal)) return group is "priority" or "origin" or "destination";
        if (metric.StartsWith("pricing.pending.", StringComparison.Ordinal)) return group == "stage";
        return group is "origin" or "destination" or "equipment" or "currency";
    }
    public static bool Valid(WorkspaceDocument? doc)
    {
        if (doc?.Dashboards is null || doc.Dashboards.Count > 30 || doc.HomeDashboardId is { } home && !doc.Dashboards.Any(d=>d?.Id==home)) return false;
        var ids = new HashSet<Guid>();
        foreach (var d in doc.Dashboards)
        {
            if (d is null || d.Id == Guid.Empty || !ids.Add(d.Id) || string.IsNullOrWhiteSpace(d.Name) ||
                d.Name.Length > 120 || d.Widgets is null || d.Widgets.Count > 40) return false;
            if (!DateValid(d.From) || !DateValid(d.To) ||
                d.From is not null && d.To is not null && string.CompareOrdinal(d.From, d.To) > 0) return false;
            foreach (var w in d.Widgets)
            {
                if (w is null || w.Id == Guid.Empty || !ids.Add(w.Id)) return false;
                if (w.Metric == "studio")
                {
                    if (!StudioCatalog.ValidShape(w.Query) || w.Query!.From is not null || w.Query.To is not null ||
                        w.Kind is not ("kpi" or "bar" or "table" or "line" or "doughnut" or "horizontal" or "area" or "stacked" or "pivot" or "combo" or "scatter" or "funnel" or "heatmap" or "gauge" or "waterfall" or "treemap" or "radar" or "polarArea") ||
                        w.Size is not ("compact" or "small" or "medium" or "wide") || (w.Title?.Length ?? 0) > 120 ||
                        (w.Kind is "kpi" or "gauge") != (w.Query.Dimensions.Length == 0) ||
                        w.Kind is "gauge" or "funnel" or "waterfall" or "treemap" && w.Query.Measures.Length!=1 ||
                        w.Kind is "combo" or "scatter" && w.Query.Measures.Length!=2 ||
                        w.Kind=="heatmap"&&(w.Query.Dimensions.Length!=2||w.Query.Measures.Length!=1) ||
                        w.Goal is not null && (w.Kind is not ("kpi" or "gauge")||w.Query.Measures.Length!=1||w.GoalDirection is not ("gte" or "lte")) ||
                        w.Goal is null && w.GoalDirection is not null ||
                        w.Kind=="gauge"&&(w.Goal is null or <=0 || w.GoalDirection!="gte") ||
                        w.Kind is "doughnut" or "polarArea" && w.Query.Measures.Length != 1 || w.Kind == "pivot" && w.Query.Dimensions.Length < 2 || w.Group != "none" ||
                        w.FilterGroup is not null || w.FilterValue is not null || w.Sort is not null || w.Limit is not null) return false;
                    continue;
                }
                if (w.Query is not null || w.Goal is not null || w.GoalDirection is not null || !Metrics.Contains(w.Metric) ||
                    w.Kind is not ("kpi" or "bar" or "table" or "line" or "doughnut") || !GroupAllowed(w.Metric, w.Group) ||
                    w.Size is not ("compact" or "small" or "medium" or "wide") || (w.Title?.Length ?? 0) > 120 ||
                    (w.Kind == "kpi") != (w.Group == "none") ||
                    (w.FilterGroup is null) != (w.FilterValue is null) ||
                    w.FilterGroup is not null && (w.FilterGroup == "none" || !GroupAllowed(w.Metric, w.FilterGroup) ||
                        string.IsNullOrWhiteSpace(w.FilterValue) || w.FilterValue.Length > 512) ||
                    w.Sort is not (null or "label" or "asc" or "desc") ||
                    w.Limit is < 1 or > 500 ||
                    w.Kind == "line" && w.Group is not ("month" or "week" or "day")) return false;
            }
        }
        return true;
    }
    private static bool DateValid(string? value) => value is null ||
        DateOnly.TryParseExact(value, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out _);
}
public sealed record GetWorkspaceQuery(ClaimsPrincipal User) : IQuery<DashboardWorkspace?>;
public sealed class GetWorkspaceHandler(IDashboardWorkspaceStore store) : IQueryHandler<GetWorkspaceQuery, DashboardWorkspace?>
{
    public async Task<DashboardWorkspace?> HandleAsync(GetWorkspaceQuery query, CancellationToken cancellationToken = default) =>
        WorkspacePolicy.Owner(query.User) is { } owner ? await store.ReadAsync(owner, cancellationToken) : null;
}
public sealed record SaveWorkspaceCommand(ClaimsPrincipal User, SaveWorkspaceRequest Request) : ICommand<SaveWorkspaceResult>;
public sealed class SaveWorkspaceHandler(IDashboardWorkspaceStore store) : ICommandHandler<SaveWorkspaceCommand, SaveWorkspaceResult>
{
    public async Task<SaveWorkspaceResult> HandleAsync(SaveWorkspaceCommand command, CancellationToken cancellationToken = default)
    {
        var user = command.User;
        if (WorkspacePolicy.Owner(user) is not { } owner) return new("forbidden", null);
        var request = command.Request;
        if (request.ExpectedRevision < 0 || request.ExpectedRevision == long.MaxValue || !WorkspacePolicy.Valid(request.Document))
            return new("invalid", null);
        var current = await store.ReadAsync(owner, cancellationToken);
        if (current.Revision != request.ExpectedRevision) return new("conflict", null);
        var old = current.Document.Dashboards.ToDictionary(d => d.Id);
        var next = request.Document.Dashboards.ToDictionary(d => d.Id);
        if (next.Keys.Except(old.Keys).Any() && !AnalyticsAuthorization.HasScope(user, "analytics.dashboard.create") ||
            old.Keys.Except(next.Keys).Any() && !AnalyticsAuthorization.HasScope(user, "analytics.dashboard.delete") ||
            next.Keys.Intersect(old.Keys).Any(id => !Same(old[id],next[id])) && !AnalyticsAuthorization.HasScope(user, "analytics.dashboard.edit"))
            return new("forbidden", null);
        var oldGoals=current.Document.Dashboards.SelectMany(d=>d.Widgets).Where(w=>w.Goal is not null).ToDictionary(w=>w.Id,w=>(w.Goal,w.GoalDirection));
        var newGoals=request.Document.Dashboards.SelectMany(d=>d.Widgets).Where(w=>w.Goal is not null).ToDictionary(w=>w.Id,w=>(w.Goal,w.GoalDirection));
        if(!AnalyticsAuthorization.HasScope(user,"analytics.goal.manage")&&newGoals.Any(p=>!oldGoals.TryGetValue(p.Key,out var prior)||prior!=p.Value))return new("forbidden",null);
        var saved = await store.SaveAsync(owner, request.ExpectedRevision, request.Document, cancellationToken);
        return saved is null ? new("conflict", null) : new("saved", saved);
    }
    private static bool Same(DashboardLayout a, DashboardLayout b) => a.Id == b.Id && a.Name == b.Name &&
        a.From == b.From && a.To == b.To && System.Text.Json.JsonSerializer.Serialize(a.Widgets) == System.Text.Json.JsonSerializer.Serialize(b.Widgets);
}
