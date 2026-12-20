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
builder.Services
    .AddOpenTelemetry()
    .ConfigureResource(resource =>
        resource.AddService("atlaspay-identity-api"))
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

var app = builder.Build();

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
