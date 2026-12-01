using System.Security.Claims;
using Dhole.Analytics.Application.Catalog;
using Dhole.Analytics.Domain.Catalog;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public sealed class SemanticCatalogTests
{
    private static readonly DataSourceDefinition Source = new(
        "pricing", "DholePricingService", "RateDto", "1.35.17",
        ["pricing.rate.view"], "pricing.effective-record-access", DataAvailability.Available);

    private static readonly DatasetFieldDefinition Id = new(
        "id", "Cotización", "Quote", "Stable quote identifier", FieldDataType.Identifier,
        FieldRole.Identifier, false, Sensitivity.Internal, null, null, null, null, ["pricing.rate.view"]);
    private static readonly DatasetFieldDefinition Sale = new(
        "sale", "Venta", "Sale", "Commercial sale amount in USD", FieldDataType.Decimal,
        FieldRole.Measure, false, Sensitivity.Financial, "money", "USD", null, "0.00", ["pricing.cost.view"]);

    private static DatasetDefinition Dataset => new("pricing", "quotes", 1, "Cotizaciones", "Quotes",
        "Commercial quote metadata", "One quote option", PublicationState.Published,
        ["pricing.rate.view"], [Id, Sale], DateTimeOffset.UtcNow, null, null, DataAvailability.Available);

    private static ClaimsPrincipal User(params string[] scopes) => new(
        new ClaimsIdentity(scopes.Select(scope => new Claim("scope", scope)), "jwt"));

    [TestMethod]
    public void ValidMetadataAccepted() =>
        Assert.AreEqual(0, CatalogDefinitionValidator.Validate([Source], [Dataset], [], []).Count);

    [TestMethod]
    public void AnalyticsScopeDoesNotGrantSourceAccess() =>
        Assert.AreEqual(0, CatalogMetadataPolicy.VisibleFields(User(CatalogMetadataPolicy.QueryScope), Source, Dataset).Count);

    [TestMethod]
    public void RestrictedFieldRequiresItsOwnScope()
    {
        var fields = CatalogMetadataPolicy.VisibleFields(User(CatalogMetadataPolicy.QueryScope, "pricing.rate.view"), Source, Dataset);
        CollectionAssert.AreEqual(new[] { "id" }, fields.Select(f => f.Key).ToArray());
    }

    [TestMethod]
    public void DraftOrUnavailableDatasetIsNeverVisible()
    {
        var user = User(CatalogMetadataPolicy.QueryScope, "pricing.rate.view", "pricing.cost.view");
        Assert.AreEqual(0, CatalogMetadataPolicy.VisibleFields(user, Source, Dataset with { State = PublicationState.Draft }).Count);
        Assert.AreEqual(0, CatalogMetadataPolicy.VisibleFields(user, Source, Dataset with { Availability = DataAvailability.Unavailable }).Count);
        Assert.AreEqual(0, CatalogMetadataPolicy.VisibleFields(user, Source, Dataset with { LastSuccessfulProjectionUtc = null }).Count);
    }

    [TestMethod]
    public void PublishedDatasetCannotClaimUnavailableProjection()
    {
        var errors = CatalogDefinitionValidator.Validate([Source], [Dataset with { LastSuccessfulProjectionUtc = null }], [], []);
        Assert.IsTrue(errors.Contains("dataset.unavailable:quotes"));
    }

    [TestMethod]
    public void DuplicateFieldsAndUnsafeManyToManyRejected()
    {
        var relation = new DatasetRelationshipDefinition("fanout", "quotes", 1, "id", "quotes", 1,
            "id", RelationshipCardinality.ManyToMany, true);
        var errors = CatalogDefinitionValidator.Validate([Source], [Dataset with { Fields = [Id, Id, Sale] }], [relation], []);
        Assert.IsTrue(errors.Contains("field.duplicate:quotes:id"));
        Assert.IsTrue(errors.Contains("relationship.invalid:fanout"));
    }

    [TestMethod]
    public void MetricCannotRevealRestrictedDependencies()
    {
        var metric = new MetricDefinition("sales", 1, "quotes", 1, "Ventas", "Sales", "DholePricingService",
            "Commercial sale total", "SUM(sale)", ["sale"], ["pricing.rate.view"], "Accepted quotes", "Tariffs",
            DateTimeOffset.UtcNow, PublicationState.Published, true);
        Assert.IsFalse(CatalogMetadataPolicy.CanSeeMetric(User(CatalogMetadataPolicy.QueryScope, "pricing.rate.view"), Source, Dataset, metric));
        Assert.IsTrue(CatalogMetadataPolicy.CanSeeMetric(User(CatalogMetadataPolicy.QueryScope, "pricing.rate.view", "pricing.cost.view"), Source, Dataset, metric));
    }
}
