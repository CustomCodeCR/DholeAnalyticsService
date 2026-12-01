using Dhole.Analytics.Application.Catalog;
using Dhole.Analytics.Persistence.Catalog;
using CustomCodeFramework.Postgres.DependencyInjection;
using CustomCodeFramework.Postgres.EntityFramework.DependencyInjection;
using Dhole.Analytics.Persistence.DbContexts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
namespace Dhole.Analytics.Persistence.DependencyInjection;
public static class PersistenceServiceCollectionExtensions {public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration) {services.AddCustomCodePostgres(configuration);services.AddCustomCodePostgresEntityFramework<ServiceDbContext>();services.AddScoped<ICatalogRevisionStore, CatalogRevisionStore>();return services;}}
