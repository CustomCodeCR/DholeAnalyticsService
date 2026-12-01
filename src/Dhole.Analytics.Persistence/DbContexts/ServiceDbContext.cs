using Dhole.Analytics.Persistence.Dashboards;
using Dhole.Analytics.Persistence.Ingestion;
using Dhole.Analytics.Persistence.Catalog;
using CustomCodeFramework.Messaging.Inbox;
using CustomCodeFramework.Messaging.Outbox;
using CustomCodeFramework.Postgres.EntityFramework.Configurations;
using CustomCodeFramework.Postgres.EntityFramework.DbContexts;
using Microsoft.EntityFrameworkCore;
namespace Dhole.Analytics.Persistence.DbContexts;
public sealed class ServiceDbContext(DbContextOptions<ServiceDbContext> options) : AppDbContextBase(options) {
 public DbSet<InboxMessage> InboxMessages => Set<InboxMessage>(); public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
 public DbSet<CatalogRevisionRow> CatalogRevisions => Set<CatalogRevisionRow>();
 public DbSet<PricingSaleCurrentRow> PricingSalesCurrent => Set<PricingSaleCurrentRow>();
 public DbSet<PricingSaleRevisionRow> PricingSaleRevisions => Set<PricingSaleRevisionRow>();
 public DbSet<PricingSaleReceiptRow> PricingSaleReceipts => Set<PricingSaleReceiptRow>();
 public DbSet<DashboardWorkspaceRow> DashboardWorkspaces => Set<DashboardWorkspaceRow>();
 public DbSet<DashboardWorkspaceRevisionRow> DashboardWorkspaceRevisions => Set<DashboardWorkspaceRevisionRow>();
 public DbSet<SharedDashboardRow> SharedDashboards => Set<SharedDashboardRow>();
 protected override void OnModelCreating(ModelBuilder modelBuilder) {modelBuilder.HasDefaultSchema("analytics"); base.OnModelCreating(modelBuilder); modelBuilder.ApplyConfiguration(new OutboxMessageConfiguration()); modelBuilder.ApplyConfiguration(new InboxMessageConfiguration());modelBuilder.ApplyConfiguration(new CatalogRevisionConfiguration());modelBuilder.ApplyConfiguration(new DashboardWorkspaceConfiguration());modelBuilder.ApplyConfiguration(new DashboardWorkspaceRevisionConfiguration());modelBuilder.ApplyConfiguration(new SharedDashboardConfiguration());modelBuilder.ApplyConfiguration(new PricingSaleCurrentRowConfiguration());modelBuilder.ApplyConfiguration(new PricingSaleRevisionRowConfiguration());modelBuilder.ApplyConfiguration(new PricingSaleReceiptRowConfiguration());}
}
