using System.Security.Claims;
using CustomCodeFramework.Cqrs.Commands;
using CustomCodeFramework.Cqrs.Queries;
using Dhole.Analytics.Domain.Catalog;

namespace Dhole.Analytics.Application.Catalog;

public interface ICatalogRevisionStore
{
    Task<CatalogRevision?> LatestAsync(CancellationToken ct);
    Task<CatalogRevision?> FindAsync(long revision, CancellationToken ct);
    // Atomic append; a competing write to the same revision returns null.
    Task<CatalogRevision?> AppendDraftAsync(long expectedRevision, string actor, CatalogDocument document, CancellationToken ct);
}

public sealed record CatalogReadResult(
    IReadOnlyList<DatasetDefinition> Datasets, IReadOnlyList<MetricDefinition> Metrics);
public sealed record SaveCatalogDraftRequest(long ExpectedRevision, CatalogDocument Document);
public sealed record SaveCatalogResult(string Status, long? Revision, IReadOnlyList<string> Errors);

public sealed record GetCatalogQuery(ClaimsPrincipal User, string? Search, string? DatasetKey = null, int? SchemaVersion = null, CatalogReadAccess Access = CatalogReadAccess.Datasets)
    : IQuery<CatalogReadResult>;
public sealed record GetCatalogDraftQuery(ClaimsPrincipal User, long? Revision = null) : IQuery<CatalogRevision?>;
public sealed record SaveCatalogDraftCommand(ClaimsPrincipal User, SaveCatalogDraftRequest Request)
    : ICommand<SaveCatalogResult>;

public sealed class GetCatalogHandler(ICatalogRevisionStore store) : IQueryHandler<GetCatalogQuery, CatalogReadResult>
{
    public async Task<CatalogReadResult> HandleAsync(GetCatalogQuery query, CancellationToken cancellationToken = default)
    {
        var required = CatalogEndpointScopes.ReadScope(query.Access);
        if (required is null || !AnalyticsAuthorization.HasScope(query.User, required) ||
            (query.Access == CatalogReadAccess.DatasetDetail && (query.DatasetKey is null || query.SchemaVersion is null)))
            return new([], []);
        var revision = await store.LatestAsync(cancellationToken);
        if (revision is null) return new([], []);
        var document = revision.Document;
        var visible = new List<DatasetDefinition>();
        var metrics = new List<MetricDefinition>();
        foreach (var dataset in document.Datasets)
        {
            if (query.DatasetKey is not null && dataset.Key != query.DatasetKey ||
                query.SchemaVersion is not null && dataset.SchemaVersion != query.SchemaVersion) continue;
            var source = document.Sources.FirstOrDefault(s => s.Key == dataset.SourceKey);
            if (source is null) continue;
            var fields = CatalogMetadataPolicy.VisibleFieldsForScope(query.User, source, dataset, required);
            if (fields.Count == 0) continue;
            // Search only visible metadata; never allow restricted fields to affect matching.
            var term = query.Search?.Trim();
            bool Matches(string value) => term is null || value.Contains(term, StringComparison.OrdinalIgnoreCase);
            var selected = string.IsNullOrEmpty(term) || Matches(dataset.NameEs) || Matches(dataset.NameEn) ||
                Matches(dataset.Key) || fields.Any(f => Matches(f.NameEs) || Matches(f.NameEn) || Matches(f.Key));
            var allowedMetrics = document.Metrics.Where(m =>
                CatalogMetadataPolicy.CanSeeMetricForScope(query.User, source, dataset, m, required) &&
                (string.IsNullOrEmpty(term) || Matches(m.NameEs) || Matches(m.NameEn) || Matches(m.Key))).ToArray();
            if (query.Access != CatalogReadAccess.Metrics && selected) visible.Add(dataset with { Fields = fields });
            if (query.Access == CatalogReadAccess.Metrics) metrics.AddRange(allowedMetrics);
        }
        return new(visible, metrics);
    }
}

public sealed class GetCatalogDraftHandler(ICatalogRevisionStore store) : IQueryHandler<GetCatalogDraftQuery, CatalogRevision?>
{
    public Task<CatalogRevision?> HandleAsync(GetCatalogDraftQuery query, CancellationToken cancellationToken = default)
    {
        if (!AnalyticsAuthorization.HasScope(query.User, query.Revision.HasValue ? CatalogEndpointScopes.DraftDetail : CatalogEndpointScopes.DraftView)) return Task.FromResult<CatalogRevision?>(null);
        return query.Revision is { } revision
            ? store.FindAsync(revision, cancellationToken) : store.LatestAsync(cancellationToken);
    }
}

public sealed class SaveCatalogDraftHandler(ICatalogRevisionStore store) : ICommandHandler<SaveCatalogDraftCommand, SaveCatalogResult>
{
    public async Task<SaveCatalogResult> HandleAsync(SaveCatalogDraftCommand command, CancellationToken cancellationToken = default)
    {
        if (!AnalyticsAuthorization.HasScope(command.User, CatalogEndpointScopes.DraftCreate))
            return new("forbidden", null, []);
        var actor = command.User.FindFirst("user_id")?.Value ?? command.User.FindFirst(ClaimTypes.NameIdentifier)?.Value ??
            command.User.FindFirst("sub")?.Value;
        if (!Guid.TryParse(actor, out var actorId) || actorId == Guid.Empty)
            return new("forbidden", null, []);
        if (command.Request.ExpectedRevision < 0 || command.Request.ExpectedRevision == long.MaxValue)
            return new("invalid", null, ["catalog.revision.invalid"]);
        var errors = CatalogDraftRules.Validate(command.Request.Document);
        if (errors.Count != 0) return new("invalid", null, errors);
        var saved = await store.AppendDraftAsync(command.Request.ExpectedRevision, actorId.ToString("D"),
            command.Request.Document, cancellationToken);
        return saved is null ? new("conflict", null, ["catalog.revision.conflict"]) : new("saved", saved.Revision, []);
    }
}
