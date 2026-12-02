using System.Text.Json;
using Dhole.Analytics.Contracts.Ingestion;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public sealed class DirtyRecordEventTests
{
    [TestMethod]
    public void OnlyKnownSourceKindPairsAreAccepted()
    {
        var value=new DirtyRecordEventV1(Guid.NewGuid(),"DholePricingService","pricing.analytics.record.changed.v1",1,
            DateTimeOffset.UtcNow,"rate",Guid.NewGuid(),"updated");
        Assert.IsTrue(DirtyRecordEventV1.IsAllowed(value));
        Assert.IsFalse(DirtyRecordEventV1.IsAllowed(value with { SourceService="DholeCRMService" }));
        Assert.IsFalse(DirtyRecordEventV1.IsAllowed(value with { EntityKind="supplier-bank" }));
        Assert.IsFalse(DirtyRecordEventV1.IsAllowed(value with { RecordId=Guid.Empty }));
        var root=JsonSerializer.SerializeToElement(value,new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.AreEqual(value,DirtyRecordEventV1.Parse(root));
    }

    [TestMethod]
    public void DynamicsConnectionHintsAreNotRecordFacts()
    {
        var value=new DirtyRecordEventV1(Guid.NewGuid(),"DholeDynamicsConnectorService","dynamics.analytics.record.changed.v1",1,
            DateTimeOffset.UtcNow,"sync-connection",Guid.NewGuid(),"updated");
        Assert.IsTrue(DirtyRecordEventV1.IsAllowed(value));
        Assert.IsFalse(DirtyRecordEventV1.IsAllowed(value with {EntityKind="invoice"}));
        Assert.IsFalse(DirtyRecordEventV1.IsAllowed(value with {Action="deleted"}));
    }

    [TestMethod]
    public void UnrecognizedPayloadFieldsAreRejected()
    {
        var root=JsonSerializer.SerializeToElement(new {eventId=Guid.NewGuid(),sourceService="DholePricingService",
            eventName="pricing.analytics.record.changed.v1",schemaVersion=1,occurredAtUtc=DateTimeOffset.UtcNow,
            entityKind="rate",recordId=Guid.NewGuid(),action="updated",companyId=Guid.NewGuid()});
        Assert.IsNull(DirtyRecordEventV1.Parse(root));
    }

    [TestMethod]
    public void AiAndExtractionHintsAcceptOnlyApprovedJobs()
    {
        var value=new DirtyRecordEventV1(Guid.NewGuid(),"DholeAIService","ai.analytics.record.changed.v1",1,
            DateTimeOffset.UtcNow,"execution",Guid.NewGuid(),"updated");
        Assert.IsTrue(DirtyRecordEventV1.IsAllowed(value));
        Assert.IsFalse(DirtyRecordEventV1.IsAllowed(value with {EntityKind="connection"}));
        Assert.IsFalse(DirtyRecordEventV1.IsAllowed(value with {EntityKind="prompt"}));
        Assert.IsFalse(DirtyRecordEventV1.IsAllowed(value with {SourceService="DholeDataExtractionService"}));
        var extraction=value with {SourceService="DholeDataExtractionService",
            EventName="extraction.analytics.record.changed.v1",EntityKind="airequest"};
        Assert.IsTrue(DirtyRecordEventV1.IsAllowed(extraction));
        Assert.IsFalse(DirtyRecordEventV1.IsAllowed(extraction with {EntityKind="document"}));
        Assert.IsFalse(DirtyRecordEventV1.IsAllowed(extraction with {EntityKind="email-account"}));
    }

    [TestMethod]
    public void StorageAgentAndContentHintsExcludeConfidentialEntities()
    {
        var value=new DirtyRecordEventV1(Guid.NewGuid(),"DholeStorageService","storage.analytics.record.changed.v1",1,
            DateTimeOffset.UtcNow,"file",Guid.NewGuid(),"updated");
        Assert.IsTrue(DirtyRecordEventV1.IsAllowed(value));
        Assert.IsFalse(DirtyRecordEventV1.IsAllowed(value with {EntityKind="provider"}));
        var agent=value with {SourceService="DholeAgentService",EventName="agent.analytics.record.changed.v1",EntityKind="schedule"};
        Assert.IsTrue(DirtyRecordEventV1.IsAllowed(agent));
        Assert.IsFalse(DirtyRecordEventV1.IsAllowed(agent with {EntityKind="credential"}));
        var content=value with {SourceService="DholeContentService",EventName="content.analytics.record.changed.v1",EntityKind="campaign"};
        Assert.IsTrue(DirtyRecordEventV1.IsAllowed(content));
        Assert.IsFalse(DirtyRecordEventV1.IsAllowed(content with {EntityKind="submission"}));
    }
}
