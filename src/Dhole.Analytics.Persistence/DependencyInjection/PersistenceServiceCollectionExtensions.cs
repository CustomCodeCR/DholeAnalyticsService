using Dhole.Analytics.Application.Dashboards;
using Dhole.Analytics.Persistence.Dashboards;
using Dhole.Analytics.Persistence.Queries;
using Dhole.Analytics.Application.Ingestion;
using Dhole.Analytics.Persistence.Ingestion;
using Dhole.Analytics.Application.Catalog;
using Dhole.Analytics.Persistence.Catalog;
using CustomCodeFramework.Postgres.DependencyInjection;
using CustomCodeFramework.Postgres.EntityFramework.DependencyInjection;
using Dhole.Analytics.Persistence.DbContexts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
namespace Dhole.Analytics.Persistence.DependencyInjection;
public static class PersistenceServiceCollectionExtensions {public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration) {services.AddCustomCodePostgres(configuration);services.AddCustomCodePostgresEntityFramework<ServiceDbContext>();services.AddScoped<ICatalogRevisionStore, CatalogRevisionStore>();services.AddScoped<IPricingSaleProjectionStore, PricingSaleProjectionStore>();services.AddScoped<IOperationsCaseProjectionStore, OperationsCaseProjectionStore>();services.AddScoped<PricingSalesQueryExecutor>();services.AddScoped<IDashboardWorkspaceStore, DashboardWorkspaceStore>();services.AddScoped<IDashboardLibrary,DashboardLibraryStore>();return services;}}
