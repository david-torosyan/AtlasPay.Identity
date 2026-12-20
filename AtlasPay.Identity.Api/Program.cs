using Npgsql;
using OpenTelemetry.Trace;
using AtlasPay.Observability.Tracing;
using AtlasPay.Identity.Infrastructure.Observability;
using AtlasPay.Observability;
using AtlasPay.Observability.Metrics;
using AtlasPay.Identity.Api.Extensions;
using AtlasPay.Identity.Application.Features.Users.Commands;
using AtlasPay.Identity.Application.Features.Users.Commands.RevokeUserSessions;
using AtlasPay.Identity.Application.Features.Users.Commands.SendAccountActivation;
using AtlasPay.Identity.Application.Features.Users.Commands.SetUserEnabled;
using AtlasPay.Identity.Application.Features.Users.Queries.GetUserByCustomerId;
using AtlasPay.Identity.Application.Features.Users.Queries.GetUserByKeycloakId;
using AtlasPay.Identity.Infrastructure;
using Microsoft.EntityFrameworkCore;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.AddAtlasPayLogging();
builder.Services.AddHealthChecks();

builder.Services.AddControllers();
builder.Services.AddOpenApi();

builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddScoped<RegisterUserHandler>();
builder.Services.AddScoped<GetUserByCustomerIdHandler>();
builder.Services.AddScoped<SetUserEnabledHandler>();
builder.Services.AddScoped<SendAccountActivationHandler>();
builder.Services.AddScoped<GetUserByKeycloakIdHandler>();
builder.Services.AddScoped<RevokeUserSessionsHandler>();

builder.Services.AddJwtAuthentication(builder.Configuration);
builder.Services.AddApiRateLimiting();

builder.Services.AddAtlasPayObservability();
const string serviceName = "identity-api";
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
        metrics.AddAspNetCoreInstrumentation();
        metrics.AddRuntimeInstrumentation();
        metrics.AddMeter(Metrics.MeterName);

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
        .AddAspNetCoreInstrumentation(options =>
        {
            options.Filter = context =>
                !context.Request.Path.StartsWithSegments("/health") &&
                !context.Request.Path.StartsWithSegments("/metrics") &&
                !context.Request.Path.StartsWithSegments("/openapi");
        })
        .AddHttpClientInstrumentation()
        .AddNpgsql()
        .AddProcessor(new TracePrivacyProcessor())
        .AddAtlasPayTracing(
            endpoint ?? throw new InvalidOperationException("Telemetry:Tracing:Endpoint is required."),
            ratio, OtlpExportProtocol.HttpProtobuf));
}

var app = builder.Build();

var destination = enabled ? new Uri(endpoint!) : null;
app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Tracing").LogInformation(
    $"Tracing enabled={enabled} service={serviceName} sampler=ParentBased(TraceIdRatioBased({ratio})) " +
    $"protocol=http/protobuf destination={destination?.Host}:{destination?.Port}");

// Apply any pending EF Core migrations on every startup (retry while the DB is coming up).
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AtlasPay.Identity.Infrastructure.Persistence.IdentityDbContext>();
    for (var attempt = 1; ; attempt++)
    {
        try
        {
            await db.Database.MigrateAsync();
            break;
        }
        catch (Exception ex) when (attempt < 10)
        {
            app.Logger.LogWarning(ex, "Identity migration attempt {Attempt} failed; retrying in 5s", attempt);
            await Task.Delay(TimeSpan.FromSeconds(5));
        }
    }
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHealthChecks("/health");
app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapControllers();

app.Run();
