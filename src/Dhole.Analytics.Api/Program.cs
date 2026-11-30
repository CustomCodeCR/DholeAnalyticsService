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
foreach (var key in new[]{"Postgres:ConnectionString","Redis:ConnectionString","Auth:Jwt:SecretKey"}) if(string.IsNullOrWhiteSpace(builder.Configuration[key])) throw new InvalidOperationException($"Missing configuration: {key}");
builder.Services.AddCustomCodeApiWithSwagger(title:"Dhole Analytics Service",version:"v1");
builder.Services.AddApplication();builder.Services.AddPersistence(builder.Configuration);builder.Services.AddInfrastructure(builder.Configuration);
var app=builder.Build();app.UseCustomCodeApi();if(app.Environment.IsDevelopment())app.UseCustomCodeSwagger();app.UseAuthentication();app.UseAuthorization();
using(var scope=app.Services.CreateScope()){await scope.ServiceProvider.GetRequiredService<ServiceDbContext>().Database.MigrateAsync();}
app.MapGet("/health",async(ServiceDbContext db,CancellationToken ct)=>await db.Database.CanConnectAsync(ct)?Results.Ok(new {service="DholeAnalyticsService",status="Healthy",version}):Results.StatusCode(503)).AllowAnonymous();
app.MapGet("/api/analytics/status",(HttpContext context)=>AnalyticsAuthorization.HasScope(context.User,"analytics.dashboard.view")?Results.Ok(new {service="DholeAnalyticsService",version,datasetsEnabled=false}):Results.Forbid()).RequireAuthorization();
app.Run();
