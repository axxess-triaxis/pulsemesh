using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using PulseMesh.Api;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("Postgres")
    ?? throw new InvalidOperationException("ConnectionStrings:Postgres must be configured.");

builder.Services.AddDbContext<IncidentDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService("pulsemesh-api"))
    .WithTracing(tracing => tracing
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddOtlpExporter())
    .WithMetrics(metrics => metrics
        .AddAspNetCoreInstrumentation()
        .AddRuntimeInstrumentation()
        .AddOtlpExporter());
builder.Logging.AddOpenTelemetry(logging =>
{
    logging.IncludeFormattedMessage = true;
    logging.IncludeScopes = true;
    logging.AddOtlpExporter();
});
builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
    policy.WithOrigins("http://localhost:4200").AllowAnyHeader().AllowAnyMethod()));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddHostedService<OutboxPublisher>();

var app = builder.Build();
await using (var scope = app.Services.CreateAsyncScope())
{
    var database = scope.ServiceProvider.GetRequiredService<IncidentDbContext>();
    await database.Database.EnsureCreatedAsync();
}

app.UseCors();
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapGet("/health/ready", async (IncidentDbContext database, CancellationToken cancellationToken) =>
    await database.Database.CanConnectAsync(cancellationToken)
        ? (IResult)Results.Ok(new { status = "ready" })
        : Results.StatusCode(StatusCodes.Status503ServiceUnavailable));

app.MapGet("/api/v1/incidents", async (
    HttpRequest httpRequest,
    IncidentDbContext database,
    IConfiguration configuration,
    CancellationToken cancellationToken) =>
{
    var tenantId = GetDevelopmentTenantId(httpRequest, configuration);
    var incidents = await database.Incidents
        .Where(incident => incident.TenantId == tenantId)
        .OrderByDescending(incident => incident.CreatedAt)
        .Take(100)
        .ToListAsync(cancellationToken);
    return Results.Ok(incidents.Select(IncidentResponse.From));
}).WithName("ListIncidents");

app.MapGet("/api/v1/incidents/{id:guid}", async (
    Guid id,
    HttpRequest httpRequest,
    IncidentDbContext database,
    IConfiguration configuration,
    CancellationToken cancellationToken) =>
{
    var tenantId = GetDevelopmentTenantId(httpRequest, configuration);
    var incident = await database.Incidents.FirstOrDefaultAsync(
        candidate => candidate.Id == id && candidate.TenantId == tenantId,
        cancellationToken);
    return incident is null
        ? (IResult)Results.NotFound()
        : Results.Ok(IncidentResponse.From(incident));
}).WithName("GetIncident");

app.MapPost("/api/v1/incidents", async (
    CreateIncidentRequest? request,
    HttpRequest httpRequest,
    IncidentDbContext database,
    IConfiguration configuration,
    CancellationToken cancellationToken) =>
{
    if (request is null)
    {
        return (IResult)Results.BadRequest(new { error = "An incident request body is required." });
    }

    var errors = request.Validate();
    if (errors.Count > 0)
    {
        return (IResult)Results.ValidationProblem(errors);
    }

    var tenantId = GetDevelopmentTenantId(httpRequest, configuration);

    var incident = new Incident
    {
        Id = Guid.NewGuid(),
        TenantId = tenantId,
        Title = request.Title!.Trim(),
        Description = request.Description!.Trim(),
        Severity = request.Severity!.Trim().ToLowerInvariant(),
        Status = "open",
        CreatedAt = DateTimeOffset.UtcNow
    };

    var correlationId = httpRequest.Headers["X-Correlation-Id"].FirstOrDefault();
    if (string.IsNullOrWhiteSpace(correlationId) || correlationId.Length > 128)
    {
        correlationId = Guid.NewGuid().ToString();
    }

    var envelope = new IncidentSubmittedEvent(
        Guid.NewGuid(),
        "incident.submitted",
        1,
        incident.CreatedAt,
        correlationId,
        tenantId,
        new IncidentSubmittedPayload(
            incident.Id,
            incident.Title,
            incident.Description,
            incident.Severity,
            incident.Status));

    database.Incidents.Add(incident);
    database.OutboxMessages.Add(new OutboxMessage
    {
        Id = Guid.NewGuid(),
        Topic = configuration["Kafka:Topic"] ?? "pulsemesh.incidents.v1",
        Key = incident.Id.ToString(),
        Payload = JsonSerializer.Serialize(envelope, JsonOptions.Web),
        OccurredAt = incident.CreatedAt
    });
    await database.SaveChangesAsync(cancellationToken);

    return (IResult)Results.Created($"/api/v1/incidents/{incident.Id}", IncidentResponse.From(incident));
}).WithName("SubmitIncident");

app.Run();

static string GetDevelopmentTenantId(HttpRequest request, IConfiguration configuration)
{
    var tenantId = request.Headers["X-Tenant-Id"].FirstOrDefault()
        ?? configuration["Tenant:DevelopmentTenantId"]
        ?? "local-demo";
    if (tenantId.Length is 0 or > 128)
    {
        throw new BadHttpRequestException("X-Tenant-Id must be between 1 and 128 characters.");
    }

    return tenantId;
}

public partial class Program { }
