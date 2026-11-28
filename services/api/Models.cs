using System.Text.Json;
using System.Text.Json.Serialization;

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
