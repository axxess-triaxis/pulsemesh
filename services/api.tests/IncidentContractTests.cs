using System.Text.Json;
using PulseMesh.Api;
using Xunit;

namespace PulseMesh.Api.Tests;

public sealed class IncidentContractTests
{
    [Fact]
    public void RequestValidationRejectsInvalidSeverityAndMissingDescription()
    {
        var errors = new CreateIncidentRequest("API outage", " ", "urgent").Validate();

        Assert.Contains("description", errors.Keys);
        Assert.Contains("severity", errors.Keys);
    }

    [Fact]
    public void EventSerializationUsesVersionedCamelCaseEnvelope()
    {
        var incidentId = Guid.NewGuid();
        var message = new IncidentSubmittedEvent(
            Guid.NewGuid(),
            "incident.submitted",
            1,
            DateTimeOffset.Parse("2026-01-15T10:30:00Z"),
            "correlation",
            "demo-tenant",
            new IncidentSubmittedPayload(incidentId, "Demo", "Synthetic", "medium", "open"));

        using var document = JsonDocument.Parse(JsonSerializer.Serialize(message, JsonOptions.Web));
        var root = document.RootElement;
        Assert.Equal("incident.submitted", root.GetProperty("eventType").GetString());
        Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
        Assert.Equal(incidentId.ToString(), root.GetProperty("payload").GetProperty("incidentId").GetString());
    }
}
