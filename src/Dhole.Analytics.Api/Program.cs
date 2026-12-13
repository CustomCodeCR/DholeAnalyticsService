using Dhole.Analytics.Api.Endpoints;
using CustomCodeFramework.Core.Abstractions;
using Dhole.Analytics.Infrastructure.Time;
using CustomCodeFramework.Api.DependencyInjection;
using CustomCodeFramework.Api.Swagger;
using Dhole.Analytics.Application;
using Dhole.Analytics.Application.DependencyInjection;
using Dhole.Analytics.Infrastructure.DependencyInjection;
using Dhole.Analytics.Persistence.DependencyInjection;
using Dhole.Analytics.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore;
var version = typeof(Program).Assembly.GetName().Version!.ToString(3);
var builder = WebApplication.CreateBuilder(args);
// Match the finite ecosystem header budget for granular JWT claims.
builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestHeadersTotalSize = 128 * 1024;
    options.Limits.Http2.MaxRequestHeaderFieldSize = 128 * 1024;
});
foreach (var key in new[]{"Postgres:ConnectionString","Redis:ConnectionString","Auth:Jwt:SecretKey"}) if(string.IsNullOrWhiteSpace(builder.Configuration[key])) throw new InvalidOperationException($"Missing configuration: {key}");
builder.Services.AddCustomCodeApiWithSwagger(title:"Dhole Analytics Service",version:"v1");
builder.Services.AddSingleton<IDateTimeProvider, SystemDateTimeProvider>();
builder.Services.AddApplication();builder.Services.AddPersistence(builder.Configuration);builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHttpClient("analytics-owner", client => { client.Timeout=TimeSpan.FromSeconds(20); client.MaxResponseContentBufferSize=16*1024*1024; })
    .ConfigurePrimaryHttpMessageHandler(()=>new HttpClientHandler { AllowAutoRedirect=false, UseCookies=false });
var app=builder.Build();app.UseCustomCodeApi();if(app.Environment.IsDevelopment())app.UseCustomCodeSwagger();app.UseAuthentication();app.UseAuthorization();
using(var scope=app.Services.CreateScope()){await scope.ServiceProvider.GetRequiredService<ServiceDbContext>().Database.MigrateAsync();}
app.MapGet("/health", async (ServiceDbContext db, IServiceProvider services, CancellationToken ct) =>
{
    try
    {
        if (!await db.Database.CanConnectAsync(ct) || (await db.Database.GetPendingMigrationsAsync(ct)).Any())
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        var redis = services.GetRequiredService<StackExchange.Redis.IConnectionMultiplexer>();
        await redis.GetDatabase().PingAsync().WaitAsync(TimeSpan.FromSeconds(3), ct);
        return Results.Ok(new { service = "DholeAnalyticsService", status = "Healthy", version });
    }
    catch (Exception ex) when (!ct.IsCancellationRequested)
    {
        app.Logger.LogWarning("Analytics readiness failed ({FailureType})", ex.GetType().Name);
        return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    }
}).AllowAnonymous();
// Runtime-only production provisioning does not publish unaccepted business endpoints.
if (!builder.Configuration.GetValue<bool>("Analytics:RuntimeOnly"))
{
    app.MapGet("/api/analytics/status",(HttpContext context)=>AnalyticsAuthorization.HasScope(context.User,AnalyticsEndpointScopes.Status)?Results.Ok(new {service="DholeAnalyticsService",version,datasetsEnabled=false}):Results.Forbid()).RequireAuthorization();
    app.MapCatalogEndpoints();
    app.MapPreviewEndpoints();
    app.MapDashboardEndpoints();
    app.MapStudioEndpoints();
}
app.Run();
