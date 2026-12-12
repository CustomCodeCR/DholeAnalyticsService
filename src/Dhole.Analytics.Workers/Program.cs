using CustomCodeFramework.Core.Abstractions;
using Dhole.Analytics.Infrastructure.Time;
using Dhole.Analytics.Workers.Security;
using Dhole.Analytics.Application.DependencyInjection;
using CustomCodeFramework.Messaging.DependencyInjection;
using CustomCodeFramework.Messaging.Outbox.DependencyInjection;
using CustomCodeFramework.Redis.DependencyInjection;
using CustomCodeFramework.Redis.Streams.DependencyInjection;
using Dhole.Analytics.Persistence.DependencyInjection;
using Dhole.Analytics.Worker.Outbox;
var builder=Host.CreateApplicationBuilder(args);
foreach(var key in new[]{"Postgres:ConnectionString","Redis:ConnectionString"}) if(string.IsNullOrWhiteSpace(builder.Configuration[key])) throw new InvalidOperationException($"Missing configuration: {key}");
builder.Services.AddSingleton<IDateTimeProvider, SystemDateTimeProvider>();
builder.Services.AddScoped<ICurrentUser, WorkerCurrentUser>();
builder.Services.AddApplication();
builder.Services.AddPersistence(builder.Configuration);builder.Services.AddCustomCodeRedis(builder.Configuration);builder.Services.AddCustomCodeRedisStreams(builder.Configuration);builder.Services.AddCustomCodeMessaging(builder.Configuration);builder.Services.AddCustomCodeMessagingOutbox(builder.Configuration);builder.Services.AddCustomCodeOutboxProcessor<OutboxProcessor>();builder.Services.AddCustomCodeInboxProcessor<InboxProcessor>();builder.Services.AddCustomCodeMessagingOutboxHostedServices();
// Source-specific inbox consumers and SignalR invalidations require approved event contracts; not enabled in foundation.
builder.Services.AddHostedService<Dhole.Analytics.Workers.Ingestion.WarehouseIngestionWorker>();
await builder.Build().RunAsync();
