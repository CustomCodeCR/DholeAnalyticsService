using Dhole.Analytics.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Dhole.Analytics.Persistence.Migrations;

[DbContext(typeof(ServiceDbContext))]
[Migration("20261202154000_AddIngestionChangeReceipts")]
public sealed class AddIngestionChangeReceipts : Migration
{
    protected override void Up(MigrationBuilder m) => m.Sql("""
CREATE TABLE analytics.ingestion_change_receipts (
    event_id uuid PRIMARY KEY,
    source_service text NOT NULL,
    event_name text NOT NULL,
    entity_kind text NOT NULL,
    record_id uuid NOT NULL,
    action text NOT NULL CHECK (action IN ('created','updated','deleted')),
    occurred_at_utc timestamptz NOT NULL,
    received_at_utc timestamptz NOT NULL DEFAULT now(),
    payload_hash text NOT NULL,
    reconciled_at_utc timestamptz NULL
);
CREATE INDEX ix_ingestion_change_pending ON analytics.ingestion_change_receipts
    (received_at_utc,event_id) WHERE reconciled_at_utc IS NULL;
CREATE INDEX ix_ingestion_change_record ON analytics.ingestion_change_receipts
    (source_service,entity_kind,record_id,received_at_utc);
""");

    protected override void Down(MigrationBuilder m) => throw new NotSupportedException(
        "Preserve committed ingestion receipts during rollback; disable the worker instead.");
}
