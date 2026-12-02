using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using PulseMesh.Api;

var builder = WebApplication.CreateBuilder(args);
var isDevelopment = builder.Environment.IsDevelopment();
var connectionString = builder.Configuration.GetConnectionString("Postgres")
    ?? throw new InvalidOperationException("ConnectionStrings:Postgres must be configured.");

if (!isDevelopment)
{
    var authority = builder.Configuration["Authentication:Authority"];
    var audience = builder.Configuration["Authentication:Audience"];
    var tenantClaim = builder.Configuration["Authentication:TenantClaim"] ?? "tenant_id";
    var tokenUse = builder.Configuration["Authentication:TokenUse"];
    if (string.IsNullOrWhiteSpace(authority)
        || string.IsNullOrWhiteSpace(audience)
        || string.IsNullOrWhiteSpace(tokenUse))
    {
        throw new InvalidOperationException(
            "Authentication:Authority, Authentication:Audience, and Authentication:TokenUse must be configured outside Development.");
    }

    builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddJwtBearer(options =>
        {
            options.Authority = authority;
            options.RequireHttpsMetadata = true;
            options.MapInboundClaims = false;
            options.TokenValidationParameters.ValidateIssuer = true;
            options.TokenValidationParameters.ValidateIssuerSigningKey = true;
            options.TokenValidationParameters.ValidateLifetime = true;
            options.TokenValidationParameters.ValidateAudience = false;
            options.Events = new JwtBearerEvents
            {
                OnTokenValidated = context =>
                {
                    if (context.Principal is null
                        || !OidcTokenClaims.HasExpectedAudience(context.Principal, audience, tokenUse))
                    {
                        context.Fail("Token audience or token use is invalid.");
                    }

                    return Task.CompletedTask;
                }
            };
        });
    builder.Services.AddAuthorization(options =>
    {
        options.FallbackPolicy = new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .RequireAssertion(context =>
            {
                var tenantId = context.User.FindFirst(tenantClaim)?.Value;
                return !string.IsNullOrWhiteSpace(tenantId) && tenantId.Length <= TenantContext.MaxLength;
            })
            .Build();
    });
}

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
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<AssignmentService>();

var app = builder.Build();
await using (var scope = app.Services.CreateAsyncScope())
{
    var database = scope.ServiceProvider.GetRequiredService<IncidentDbContext>();
    await database.Database.EnsureCreatedAsync();
}

app.UseCors();
if (!isDevelopment)
{
    app.UseAuthentication();
    app.UseAuthorization();
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
app.MapGet("/health/ready", async (IncidentDbContext database, CancellationToken cancellationToken) =>
    await database.Database.CanConnectAsync(cancellationToken)
        ? (IResult)Results.Ok(new { status = "ready" })
        : Results.StatusCode(StatusCodes.Status503ServiceUnavailable))
    .AllowAnonymous();

app.MapGet("/api/v1/incidents", async (
    HttpRequest httpRequest,
    IncidentDbContext database,
    IConfiguration configuration,
    CancellationToken cancellationToken) =>
{
    var tenantId = TenantContext.FromRequest(httpRequest, configuration, isDevelopment);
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
    var tenantId = TenantContext.FromRequest(httpRequest, configuration, isDevelopment);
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

    var tenantId = TenantContext.FromRequest(httpRequest, configuration, isDevelopment);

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

var assignments = app.MapGroup("/api/v1/incidents/{incidentId:guid}/assignments");

assignments.MapGet("", async (
    Guid incidentId,
    HttpRequest httpRequest,
    AssignmentService service,
    IConfiguration configuration,
    CancellationToken cancellationToken) =>
{
    var tenantId = TenantContext.FromRequest(httpRequest, configuration, isDevelopment);
    var listed = await service.ListAsync(tenantId, incidentId, cancellationToken);
    return listed is null
        ? (IResult)Results.NotFound()
        : Results.Ok(listed.Select(AssignmentResponse.From));
}).WithName("ListAssignments");

assignments.MapGet("/{assignmentId:guid}", async (
    Guid incidentId,
    Guid assignmentId,
    HttpRequest httpRequest,
    AssignmentService service,
    IConfiguration configuration,
    CancellationToken cancellationToken) =>
{
    var tenantId = TenantContext.FromRequest(httpRequest, configuration, isDevelopment);
    var assignment = await service.GetAsync(tenantId, incidentId, assignmentId, cancellationToken);
    return assignment is null
        ? (IResult)Results.NotFound()
        : Results.Ok(AssignmentResponse.From(assignment));
}).WithName("GetAssignment");

assignments.MapPost("", async (
    Guid incidentId,
    CreateAssignmentRequest? request,
    HttpRequest httpRequest,
    AssignmentService service,
    IConfiguration configuration,
    CancellationToken cancellationToken) =>
{
    if (request is null)
    {
        return (IResult)Results.BadRequest(new { error = "An assignment request body is required." });
    }

    var tenantId = TenantContext.FromRequest(httpRequest, configuration, isDevelopment);
    var assignedBy = ActorContext.FromRequest(httpRequest, configuration, isDevelopment);
    var result = await service.AssignAsync(tenantId, incidentId, request, assignedBy, cancellationToken);
    return result.Outcome switch
    {
        AssignmentOutcome.Created => Results.Created(
            $"/api/v1/incidents/{incidentId}/assignments/{result.Assignment!.Id}",
            AssignmentResponse.From(result.Assignment)),
        AssignmentOutcome.Invalid => Results.ValidationProblem(result.Errors!),
        AssignmentOutcome.Conflict => Results.Conflict(new { error = result.Message }),
        _ => Results.NotFound()
    };
}).WithName("AssignToIncident");

assignments.MapPost("/{assignmentId:guid}/release", async (
    Guid incidentId,
    Guid assignmentId,
    HttpRequest httpRequest,
    AssignmentService service,
    IConfiguration configuration,
    CancellationToken cancellationToken) =>
{
    var tenantId = TenantContext.FromRequest(httpRequest, configuration, isDevelopment);
    var result = await service.ReleaseAsync(tenantId, incidentId, assignmentId, cancellationToken);
    return result.Outcome switch
    {
        AssignmentOutcome.Released => Results.Ok(AssignmentResponse.From(result.Assignment!)),
        AssignmentOutcome.Conflict => Results.Conflict(new { error = result.Message }),
        _ => Results.NotFound()
    };
}).WithName("ReleaseAssignment");

app.Run();

public partial class Program { }
