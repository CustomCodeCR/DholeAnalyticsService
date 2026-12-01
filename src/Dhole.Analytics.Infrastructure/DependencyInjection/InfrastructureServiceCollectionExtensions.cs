using CustomCodeFramework.Auth.DependencyInjection;
using CustomCodeFramework.Redis.DependencyInjection;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
namespace Dhole.Analytics.Infrastructure.DependencyInjection;
public static class InfrastructureServiceCollectionExtensions {public static IServiceCollection AddInfrastructure(this IServiceCollection services,IConfiguration configuration) {services.AddCustomCodeAuth(configuration);services.PostConfigure<AuthenticationOptions>(o=>{o.DefaultAuthenticateScheme=JwtBearerDefaults.AuthenticationScheme;o.DefaultChallengeScheme=JwtBearerDefaults.AuthenticationScheme;o.DefaultScheme=JwtBearerDefaults.AuthenticationScheme;});services.AddCustomCodeRedis(configuration);return services;}}
