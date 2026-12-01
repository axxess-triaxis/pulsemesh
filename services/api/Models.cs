using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace PulseMesh.Api;

public sealed record CreateIncidentRequest(string? Title, string? Description, string? Severity)
{
    public Dictionary<string, string[]> Validate()
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(Title) || Title.Trim().Length > 160)
        {
            errors["title"] = ["Title is required and must be at most 160 characters."];
        }

        if (string.IsNullOrWhiteSpace(Description) || Description.Trim().Length > 10000)
        {
            errors["description"] = ["Description is required and must be at most 10000 characters."];
        }

        if (Severity is null || !Incident.AllowedSeverities.Contains(Severity.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            errors["severity"] = ["Severity must be low, medium, high, or critical."];
        }

        return errors;
    }
}

public sealed record IncidentResponse(
    Guid Id,
    string Title,
    string Description,
    string Severity,
    string Status,
    DateTimeOffset CreatedAt)
{
    public static IncidentResponse From(Incident incident) =>
        new(incident.Id, incident.Title, incident.Description, incident.Severity, incident.Status, incident.CreatedAt);
}

public sealed record IncidentSubmittedEvent(
    [property: JsonPropertyName("eventId")] Guid EventId,
    [property: JsonPropertyName("eventType")] string EventType,
    [property: JsonPropertyName("schemaVersion")] int SchemaVersion,
    [property: JsonPropertyName("occurredAt")] DateTimeOffset OccurredAt,
    [property: JsonPropertyName("correlationId")] string CorrelationId,
    [property: JsonPropertyName("tenantId")] string TenantId,
    [property: JsonPropertyName("payload")] IncidentSubmittedPayload Payload);

public sealed record IncidentSubmittedPayload(
    [property: JsonPropertyName("incidentId")] Guid IncidentId,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("severity")] string Severity,
    [property: JsonPropertyName("status")] string Status);

public static class JsonOptions
{
    public static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
}

public static class TenantContext
{
    public const int MaxLength = 128;

    public static string FromRequest(
        HttpRequest request,
        IConfiguration configuration,
        bool isDevelopment)
    {
        var tenantId = isDevelopment
            ? request.Headers["X-Tenant-Id"].FirstOrDefault()
                ?? configuration["Tenant:DevelopmentTenantId"]
                ?? "local-demo"
            : request.HttpContext.User.FindFirst(
                configuration["Authentication:TenantClaim"] ?? "tenant_id")?.Value;

        if (string.IsNullOrWhiteSpace(tenantId) || tenantId.Length > MaxLength)
        {
            var message = isDevelopment
                ? "X-Tenant-Id must be between 1 and 128 characters."
                : "A valid tenant claim is required.";
            throw new BadHttpRequestException(
                message,
                isDevelopment ? StatusCodes.Status400BadRequest : StatusCodes.Status403Forbidden);
        }

        return tenantId;
    }
}

public static class OidcTokenClaims
{
    public static bool HasExpectedAudience(
        ClaimsPrincipal principal,
        string expectedAudience,
        string? expectedTokenUse)
    {
        var audiences = principal.FindAll("aud").Select(claim => claim.Value).ToArray();
        var audienceMatches = audiences.Length > 0
            ? audiences.Contains(expectedAudience, StringComparer.Ordinal)
            : principal.FindFirst("client_id")?.Value == expectedAudience;
        var tokenUseMatches = string.IsNullOrWhiteSpace(expectedTokenUse)
            || principal.FindFirst("token_use")?.Value == expectedTokenUse;
        return audienceMatches && tokenUseMatches;
    }
}
