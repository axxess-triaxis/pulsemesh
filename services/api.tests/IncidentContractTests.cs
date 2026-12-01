using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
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

    [Fact]
    public void ProductionTenantContextUsesVerifiedClaimInsteadOfRequestHeader()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers["X-Tenant-Id"] = "attacker-tenant";
        context.User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("tenant_id", "verified-tenant")],
            "test"));
        var configuration = new ConfigurationBuilder().Build();

        var tenantId = TenantContext.FromRequest(context.Request, configuration, isDevelopment: false);

        Assert.Equal("verified-tenant", tenantId);
    }

    [Fact]
    public void DevelopmentTenantContextKeepsTheLocalHeaderSelector()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers["X-Tenant-Id"] = "local-tenant";
        var configuration = new ConfigurationBuilder().Build();

        var tenantId = TenantContext.FromRequest(context.Request, configuration, isDevelopment: true);

        Assert.Equal("local-tenant", tenantId);
    }

    [Fact]
    public void ProductionTenantContextRejectsMissingTenantClaim()
    {
        var context = new DefaultHttpContext();
        context.User = new ClaimsPrincipal(new ClaimsIdentity());
        var configuration = new ConfigurationBuilder().Build();

        var exception = Assert.Throws<BadHttpRequestException>(
            () => TenantContext.FromRequest(context.Request, configuration, isDevelopment: false));

        Assert.Equal(StatusCodes.Status403Forbidden, exception.StatusCode);
    }

    [Fact]
    public void OidcClaimsRequireConfiguredAudienceAndOptionalTokenUse()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("client_id", "pulsemesh-client"),
            new Claim("token_use", "access")
        ]));

        Assert.True(OidcTokenClaims.HasExpectedAudience(principal, "pulsemesh-client", "access"));
        Assert.False(OidcTokenClaims.HasExpectedAudience(principal, "other-client", "access"));
        Assert.False(OidcTokenClaims.HasExpectedAudience(principal, "pulsemesh-client", "id"));
    }

    [Fact]
    public void OidcAudienceClaimTakesPrecedenceOverClientId()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("aud", "other-api"),
            new Claim("client_id", "pulsemesh-client")
        ]));

        Assert.False(OidcTokenClaims.HasExpectedAudience(principal, "pulsemesh-client", null));
    }

    [Fact]
    public void OidcAcceptsMatchingAudienceClaim()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("aud", "pulsemesh-client")]));

        Assert.True(OidcTokenClaims.HasExpectedAudience(principal, "pulsemesh-client", null));
    }

    [Fact]
    public void OidcAudienceAllowsClientIdFallbackOnlyWhenAudienceIsAbsent()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("client_id", "pulsemesh-client")]));

        Assert.True(OidcTokenClaims.HasExpectedAudience(principal, "pulsemesh-client", null));
    }

    [Fact]
    public void OidcRejectsIdTokenEvenWhenClientAudienceMatches()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("aud", "pulsemesh-client"),
            new Claim("token_use", "id")
        ]));

        Assert.False(OidcTokenClaims.HasExpectedAudience(principal, "pulsemesh-client", "access"));
    }
}
