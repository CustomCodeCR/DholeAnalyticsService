using Dhole.Analytics.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Dhole.Analytics.Persistence.Migrations;

[DbContext(typeof(ServiceDbContext))]
[Migration("20261202155000_AddWarehouseRejectedEntries")]
public sealed class AddWarehouseRejectedEntries : Migration
{
    protected override void Up(MigrationBuilder m) => m.Sql("""
CREATE TABLE analytics.ingestion_rejected_entries (
    stream_name text NOT NULL,
    entry_id text NOT NULL,
    payload_hash text NOT NULL,
    reason text NOT NULL CHECK (reason IN ('malformed-envelope','invalid-projection','identity-conflict','unsupported-contract')),
    rejected_at_utc timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (stream_name,entry_id)
);
CREATE INDEX ix_ingestion_rejected_time ON analytics.ingestion_rejected_entries (rejected_at_utc);
""");

    protected override void Down(MigrationBuilder m) => throw new NotSupportedException(
        "Preserve ingestion rejection evidence during rollback; disable the worker instead.");
}
