using System.Text.Json;

namespace Dhole.Analytics.Contracts.Ingestion;

/// <summary>Untrusted change hint, never an analytic fact or an access grant.</summary>
public sealed record DirtyRecordEventV1(Guid EventId,string SourceService,string EventName,int SchemaVersion,
    DateTimeOffset OccurredAtUtc,string EntityKind,Guid RecordId,string Action)
{
    public static bool IsAllowed(DirtyRecordEventV1? e) => e is not null &&
        e.EventId != Guid.Empty && e.RecordId != Guid.Empty && e.SchemaVersion == 1 &&
        e.OccurredAtUtc != default && e.OccurredAtUtc.Offset == TimeSpan.Zero &&
        e.Action is ("created" or "updated" or "deleted") &&
        ((e.SourceService,e.EventName,e.EntityKind) switch
        {
            ("DholePricingService","pricing.analytics.record.changed.v1","rate" or "cost") => true,
            ("DholeCRMService","crm.analytics.record.changed.v1",
                "account" or "lead" or "contact" or "division" or "opportunity" or "activity" or "followup" or
                "opportunity-quote" or "credit-profile" or "credit-contract" or "account-viewer-grant" or "account-assignment") => true,
            ("DholeConfigService","config.analytics.record.changed.v1",
                "catalog-group" or "catalog-item" or "supplier-route" or "supplier-followup" or "supplier-route-audit") => true,
            ("DholeAIService","ai.analytics.record.changed.v1","execution" or "emailjob") => true,
            ("DholeDataExtractionService","extraction.analytics.record.changed.v1","execution" or "emailjob" or "airequest") => true,
            ("DholeStorageService","storage.analytics.record.changed.v1","file") => true,
            ("DholeAgentService","agent.analytics.record.changed.v1","execution" or "definition" or "schedule") => true,
            ("DholeContentService","content.analytics.record.changed.v1","item" or "menu" or "campaign") => true,
            ("DholeAuthService","auth.analytics.record.changed.v1","role" or "scope") => true,
            ("DholeAuditLogsService","audit.analytics.record.changed.v1","audit-event") => e.Action == "created",
            ("DholeReportsService","reports.analytics.record.changed.v1","template" or "content-event") => true,
            ("DholeNotificationsService","notifications.analytics.record.changed.v1","message") => true,
            ("DholeDynamicsConnectorService","dynamics.analytics.record.changed.v1","sync-connection") => e.Action == "updated",
            _ => false
        });

    public static DirtyRecordEventV1? Parse(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) return null;
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach(var p in root.EnumerateObject())
            if (!names.Add(p.Name) || p.Name is not ("eventId" or "sourceService" or "eventName" or "eventType" or
                "schemaVersion" or "occurredAtUtc" or "entityKind" or "recordId" or "action")) return null;
        var value = root.Deserialize<DirtyRecordEventV1>(new JsonSerializerOptions(JsonSerializerDefaults.Web));
        if (!IsAllowed(value)) return null;
        if(root.TryGetProperty("eventType",out var type) &&
            (type.ValueKind != JsonValueKind.String || type.GetString() != value!.EventName)) return null;
        return value;
    }
}
