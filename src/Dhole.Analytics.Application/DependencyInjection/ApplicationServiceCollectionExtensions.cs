using CustomCodeFramework.Cqrs.DependencyInjection;
using CustomCodeFramework.Validation.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;
namespace Dhole.Analytics.Application.DependencyInjection;
public static class ApplicationServiceCollectionExtensions {
 public static IServiceCollection AddApplication(this IServiceCollection services) {
 var assembly = typeof(ApplicationServiceCollectionExtensions).Assembly;
 services.AddCustomCodeValidation(assembly); services.AddCustomCodeCqrs(assembly); services.AddCustomCodeCqrsBehaviors(); return services; }
}
