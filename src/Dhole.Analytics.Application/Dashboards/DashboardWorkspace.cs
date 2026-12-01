using System.Security.Claims;
using CustomCodeFramework.Cqrs.Commands;
using CustomCodeFramework.Cqrs.Queries;

namespace Dhole.Analytics.Application.Dashboards;

public sealed record DashboardWidget(Guid Id, string Metric, string Kind, string Group, string Size, string? Title);
public sealed record DashboardLayout(Guid Id, string Name, string? From, string? To, IReadOnlyList<DashboardWidget> Widgets);
public sealed record WorkspaceDocument(IReadOnlyList<DashboardLayout> Dashboards);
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
        "pricing.margin.usd", "pricing.margin.crc",
        "operations.total", "operations.manual", "operations.automatic", "operations.awaiting",
        "crm.accounts", "crm.leads", "crm.opportunities", "crm.activities", "srm.suppliers", "srm.evaluations", "srm.contracts"
    };
    public static bool Valid(WorkspaceDocument? doc)
    {
        if (doc?.Dashboards is null || doc.Dashboards.Count > 30) return false;
        var ids = new HashSet<Guid>();
        foreach (var d in doc.Dashboards)
        {
            if (d is null || d.Id == Guid.Empty || !ids.Add(d.Id) || string.IsNullOrWhiteSpace(d.Name) ||
                d.Name.Length > 120 || d.Widgets is null || d.Widgets.Count > 40) return false;
            if (!DateValid(d.From) || !DateValid(d.To) ||
                d.From is not null && d.To is not null && string.CompareOrdinal(d.From, d.To) > 0) return false;
            foreach (var w in d.Widgets)
            {
                if (w is null || w.Id == Guid.Empty || !ids.Add(w.Id) || !Metrics.Contains(w.Metric) ||
                    w.Kind is not ("kpi" or "bar" or "table") || w.Group is not ("none" or "month" or "seller" or "mode") ||
                    w.Size is not ("small" or "wide") || (w.Title?.Length ?? 0) > 120 ||
                    (w.Kind == "kpi") != (w.Group == "none") ||
                    w.Group != "none" && !w.Metric.StartsWith("pricing.", StringComparison.Ordinal)) return false;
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
        var saved = await store.SaveAsync(owner, request.ExpectedRevision, request.Document, cancellationToken);
        return saved is null ? new("conflict", null) : new("saved", saved);
    }
    private static bool Same(DashboardLayout a, DashboardLayout b) => a.Id == b.Id && a.Name == b.Name &&
        a.From == b.From && a.To == b.To && a.Widgets.SequenceEqual(b.Widgets);
}
