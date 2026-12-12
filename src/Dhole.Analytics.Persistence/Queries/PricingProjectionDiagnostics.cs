using Dhole.Analytics.Application;
using Dhole.Analytics.Application.Queries;
using Dhole.Analytics.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore;

namespace Dhole.Analytics.Persistence.Queries;

// Internal diagnostic only: observed version slots are not proof of source completeness.
public sealed record PricingProjectionHealth(Guid CompanyId, long Sales, long SalesWithUnobservedVersionSlots,
    long UnobservedVersionSlots, DateTimeOffset LastIngestedAtUtc);
public sealed class PricingProjectionDiagnostics(ServiceDbContext db)
{
    public async Task<IReadOnlyList<PricingProjectionHealth>> InspectAsync(VerifiedPricingAccess access, CancellationToken ct=default)
    {
        if (!access.SourcePolicyVerified || !AnalyticsAuthorization.HasScope(access.User,"analytics.datasource.query") ||
            !AnalyticsAuthorization.HasScope(access.User,"pricing.rate-request.view-all") ||
            access.CompanyIds.Count==0 || access.CompanyIds.Any(id=>id==Guid.Empty) ||
            !access.AllowedFields.Contains("company_id",StringComparer.Ordinal))
            throw new QueryValidationException("query.source.forbidden");
        var companies=access.CompanyIds.Distinct().ToArray();
        // Aggregate in PostgreSQL, not by downloading revision history.
        var perSale=db.PricingSaleRevisions.AsNoTracking().Where(x=>companies.Contains(x.CompanyId))
            .GroupBy(x=>new {x.CompanyId,x.SaleId})
            .Select(g=>new {g.Key.CompanyId, Slots=g.Max(x=>x.AggregateVersion)-g.LongCount(), Last=g.Max(x=>x.IngestedAtUtc)});
        return await perSale.GroupBy(x=>x.CompanyId)
            .Select(g=>new PricingProjectionHealth(g.Key,g.LongCount(),g.Sum(x=>x.Slots>0?1L:0L),
                g.Sum(x=>x.Slots),g.Max(x=>x.Last))).OrderBy(x=>x.CompanyId).ToListAsync(ct);
    }
}
