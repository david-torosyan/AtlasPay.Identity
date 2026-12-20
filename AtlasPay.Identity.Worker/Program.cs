using AtlasPay.Observability;
using AtlasPay.Observability.Metrics;
using AtlasPay.Identity.Application.Abstractions.Persistence;
using AtlasPay.Identity.Infrastructure.Persistence;
using AtlasPay.Identity.Infrastructure.Persistence.Repositories;
using AtlasPay.Identity.Worker;
using AtlasPay.Identity.Worker.Kafka;
using Confluent.Kafka;
using Microsoft.EntityFrameworkCore;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;

var builder = Host.CreateApplicationBuilder(args);
builder.Logging.AddAtlasPayLogging();

builder.Services.AddDbContext<IdentityDbContext>(options =>
    options.EnableSensitiveDataLogging(false).UseNpgsql(
        builder.Configuration.GetConnectionString("IdentityDb")));

builder.Services.AddScoped<
    IOutboxPublisherRepository,
    OutboxPublisherRepository>();

builder.Services.AddSingleton<IProducer<string, string>>(_ =>
    new ProducerBuilder<string, string>(new ProducerConfig
    {
        BootstrapServers =
            builder.Configuration["Kafka:BootstrapServers"],
        Acks = Acks.All,
        EnableIdempotence = true
    })
    .SetLogHandler(static (_, _) => { }) // Native diagnostics can contain broker details.
    .Build());

builder.Services.AddSingleton<KafkaProducer>();

builder.Services.AddHostedService<Worker>();

builder.Services.AddAtlasPayObservability();
builder.Services
    .AddOpenTelemetry()
    .ConfigureResource(resource =>
        resource.AddService("atlaspay-identity-worker"))
    .WithMetrics(metrics =>
    {
        metrics.AddRuntimeInstrumentation();
        metrics.AddMeter(WorkerMetrics.MeterName);

        metrics.AddOtlpExporter(options =>
        {
            options.Protocol = OtlpExportProtocol.HttpProtobuf;

            options.Endpoint = new Uri(
                builder.Configuration["Telemetry:MetricsEndpoint"]!);
        });
    });

await builder.Build().RunAsync();