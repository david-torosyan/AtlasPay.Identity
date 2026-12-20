using Npgsql;
using OpenTelemetry.Trace;
using AtlasPay.Observability.Tracing;
using AtlasPay.Identity.Infrastructure.Observability;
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
const string serviceName = "identity-worker";
var tracing = builder.Configuration.GetSection("Telemetry:Tracing");
var enabled = tracing.GetValue<bool>("Enabled");
var ratio = tracing.GetValue("SamplingRatio", 1.0);
var endpoint = tracing["Endpoint"];

// Exception events can contain database values, URLs and other private data.
builder.Configuration["OTEL_SPAN_EVENT_COUNT_LIMIT"] = "0";
var telemetry = builder.Services
    .AddOpenTelemetry()
    .ConfigureResource(resource =>
        resource.AddService(serviceName))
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

if (enabled)
{
    telemetry.WithTracing(traces => traces
        .AddHttpClientInstrumentation()
        .AddNpgsql()
        .AddProcessor(new TracePrivacyProcessor())
        .AddAtlasPayTracing(
            endpoint ?? throw new InvalidOperationException("Telemetry:Tracing:Endpoint is required."),
            ratio, OtlpExportProtocol.HttpProtobuf));
}

var host = builder.Build();

var destination = enabled ? new Uri(endpoint!) : null;
host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Tracing").LogInformation(
    $"Tracing enabled={enabled} service={serviceName} sampler=ParentBased(TraceIdRatioBased({ratio})) " +
    $"protocol=http/protobuf destination={destination?.Host}:{destination?.Port}");
await host.RunAsync();