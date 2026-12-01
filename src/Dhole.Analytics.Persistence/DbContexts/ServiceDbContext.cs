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
 protected override void OnModelCreating(ModelBuilder modelBuilder) {modelBuilder.HasDefaultSchema("analytics"); base.OnModelCreating(modelBuilder); modelBuilder.ApplyConfiguration(new OutboxMessageConfiguration()); modelBuilder.ApplyConfiguration(new InboxMessageConfiguration());modelBuilder.ApplyConfiguration(new CatalogRevisionConfiguration());}
}
