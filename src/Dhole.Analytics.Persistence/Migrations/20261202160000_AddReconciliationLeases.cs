using Dhole.Analytics.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Dhole.Analytics.Persistence.Migrations;

[DbContext(typeof(ServiceDbContext))]
[Migration("20261202160000_AddReconciliationLeases")]
public sealed class AddReconciliationLeases : Migration
{
    protected override void Up(MigrationBuilder m) => m.Sql("""
ALTER TABLE analytics.ingestion_change_receipts
    ADD COLUMN lease_token uuid NULL,
    ADD COLUMN lease_expires_at_utc timestamptz NULL,
    ADD COLUMN attempt_count integer NOT NULL DEFAULT 0,
    ADD COLUMN next_attempt_at_utc timestamptz NOT NULL DEFAULT now();
CREATE INDEX ix_ingestion_reconciliation_due ON analytics.ingestion_change_receipts
    (next_attempt_at_utc,received_at_utc,event_id) WHERE reconciled_at_utc IS NULL;
""");

    protected override void Down(MigrationBuilder m) => throw new NotSupportedException(
        "Preserve reconciliation state during rollback.");
}
