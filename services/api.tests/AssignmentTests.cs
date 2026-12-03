using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;
using PulseMesh.Api;
using Xunit;

namespace PulseMesh.Api.Tests;

public sealed class AssignmentServiceTests : IDisposable
{
    private static readonly DateTimeOffset Start = DateTimeOffset.Parse("2026-01-15T10:30:00Z");

    private readonly IncidentDbContext database;
    private readonly FakeTimeProvider clock = new(Start);
    private readonly AssignmentService service;
    private readonly Guid incidentId = Guid.NewGuid();
    private readonly DbContextOptions<IncidentDbContext> options;

    public AssignmentServiceTests()
    {
        options = new DbContextOptionsBuilder<IncidentDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        database = new IncidentDbContext(options);
        database.Incidents.Add(new Incident
        {
            Id = incidentId,
            TenantId = "demo-tenant",
            Title = "Demo gateway latency",
            Description = "Synthetic incident",
            Severity = "medium",
            Status = "open",
            CreatedAt = Start.AddMinutes(-5)
        });
        database.SaveChanges();
        service = new AssignmentService(database, clock);
    }

    public void Dispose() => database.Dispose();

    private static CreateAssignmentRequest Request(
        string? type = "user",
        string? id = "demo-responder-01",
        string? role = "responder") =>
        new(new AssigneeRequest(type, id), role);

    [Fact]
    public async Task AssignPersistsAnActiveAssignmentForTheIncident()
    {
        var result = await service.AssignAsync("demo-tenant", incidentId, Request(), "demo-operator-01", default);

        Assert.Equal(AssignmentOutcome.Created, result.Outcome);
        var stored = await database.Assignments.SingleAsync();
        Assert.Equal(result.Assignment!.Id, stored.Id);
        Assert.Equal("demo-tenant", stored.TenantId);
        Assert.Equal(incidentId, stored.IncidentId);
        Assert.Equal("user", stored.AssigneeType);
        Assert.Equal("demo-responder-01", stored.AssigneeId);
        Assert.Equal("responder", stored.Role);
        Assert.Equal("active", stored.Status);
        Assert.Equal(Start, stored.AssignedAt);
        Assert.Equal("demo-operator-01", stored.AssignedBy);
        Assert.Null(stored.ReleasedAt);
    }

    [Fact]
    public async Task AssignNormalizesCaseAndWhitespaceOfEnumFields()
    {
        var result = await service.AssignAsync(
            "demo-tenant", incidentId, Request(" Team ", " demo-team-02 ", " Incident_Commander "), "demo-operator-01", default);

        Assert.Equal(AssignmentOutcome.Created, result.Outcome);
        Assert.Equal("team", result.Assignment!.AssigneeType);
        Assert.Equal("demo-team-02", result.Assignment.AssigneeId);
        Assert.Equal("incident_commander", result.Assignment.Role);
    }

    [Fact]
    public async Task AssignRejectsInvalidRequestsWithoutWriting()
    {
        var result = await service.AssignAsync(
            "demo-tenant", incidentId, Request("bot", "", "owner"), "demo-operator-01", default);

        Assert.Equal(AssignmentOutcome.Invalid, result.Outcome);
        Assert.Contains("assignee.type", result.Errors!.Keys);
        Assert.Contains("assignee.id", result.Errors.Keys);
        Assert.Contains("role", result.Errors.Keys);
        Assert.Empty(database.Assignments);
    }

    [Fact]
    public void ValidationRejectsMissingAssigneeAndOversizedId()
    {
        Assert.Contains("assignee", new CreateAssignmentRequest(null, "responder").Validate().Keys);
        Assert.Contains("assignee.id", Request(id: new string('x', 129)).Validate().Keys);
    }

    [Fact]
    public async Task AssignReturnsNotFoundForAnIncidentInAnotherTenant()
    {
        var result = await service.AssignAsync("other-tenant", incidentId, Request(), "demo-operator-01", default);

        Assert.Equal(AssignmentOutcome.IncidentNotFound, result.Outcome);
        Assert.Empty(database.Assignments);
    }

    [Fact]
    public async Task AssignRejectsASecondActiveAssignmentForTheSameAssignee()
    {
        await service.AssignAsync("demo-tenant", incidentId, Request(), "demo-operator-01", default);

        var duplicate = await service.AssignAsync(
            "demo-tenant", incidentId, Request(role: "observer"), "demo-operator-01", default);

        Assert.Equal(AssignmentOutcome.Conflict, duplicate.Outcome);
        Assert.Single(database.Assignments);
    }

    [Fact]
    public async Task ReleasedAssigneeCanBeAssignedAgain()
    {
        var first = await service.AssignAsync("demo-tenant", incidentId, Request(), "demo-operator-01", default);
        await service.ReleaseAsync("demo-tenant", incidentId, first.Assignment!.Id, default);

        var again = await service.AssignAsync("demo-tenant", incidentId, Request(), "demo-operator-01", default);

        Assert.Equal(AssignmentOutcome.Created, again.Outcome);
        Assert.Equal(2, await database.Assignments.CountAsync());
    }

    [Fact]
    public async Task ReleaseMarksTheAssignmentReleasedWithTheCurrentTime()
    {
        var created = await service.AssignAsync("demo-tenant", incidentId, Request(), "demo-operator-01", default);
        clock.Advance(TimeSpan.FromMinutes(30));

        var released = await service.ReleaseAsync("demo-tenant", incidentId, created.Assignment!.Id, default);

        Assert.Equal(AssignmentOutcome.Released, released.Outcome);
        var stored = await database.Assignments.SingleAsync();
        Assert.Equal("released", stored.Status);
        Assert.Equal(Start.AddMinutes(30), stored.ReleasedAt);
    }

    [Fact]
    public async Task ReleasingTwiceIsAConflictAndKeepsTheFirstReleaseTime()
    {
        var created = await service.AssignAsync("demo-tenant", incidentId, Request(), "demo-operator-01", default);
        await service.ReleaseAsync("demo-tenant", incidentId, created.Assignment!.Id, default);
        clock.Advance(TimeSpan.FromMinutes(5));

        var second = await service.ReleaseAsync("demo-tenant", incidentId, created.Assignment.Id, default);

        Assert.Equal(AssignmentOutcome.Conflict, second.Outcome);
        Assert.Equal(Start, (await database.Assignments.SingleAsync()).ReleasedAt);
    }

    [Fact]
    public async Task ConcurrentReleasesLetOnlyTheFirstSucceed()
    {
        var created = await service.AssignAsync("demo-tenant", incidentId, Request(), "demo-operator-01", default);
        var id = created.Assignment!.Id;
        using var firstContext = new IncidentDbContext(options);
        using var secondContext = new IncidentDbContext(options);
        var first = new AssignmentService(firstContext, clock);
        var second = new AssignmentService(secondContext, clock);
        // Both requests read the assignment while it is still active.
        Assert.NotNull(await first.GetAsync("demo-tenant", incidentId, id, default));
        Assert.NotNull(await second.GetAsync("demo-tenant", incidentId, id, default));

        var firstResult = await first.ReleaseAsync("demo-tenant", incidentId, id, default);
        clock.Advance(TimeSpan.FromMinutes(5));
        var secondResult = await second.ReleaseAsync("demo-tenant", incidentId, id, default);

        Assert.Equal(AssignmentOutcome.Released, firstResult.Outcome);
        Assert.Equal(AssignmentOutcome.Conflict, secondResult.Outcome);
        using var verify = new IncidentDbContext(options);
        Assert.Equal(Start, (await verify.Assignments.SingleAsync()).ReleasedAt);
    }

    [Fact]
    public async Task ReleaseCannotReachAnotherTenantsAssignment()
    {
        var created = await service.AssignAsync("demo-tenant", incidentId, Request(), "demo-operator-01", default);

        var result = await service.ReleaseAsync("other-tenant", incidentId, created.Assignment!.Id, default);

        Assert.Equal(AssignmentOutcome.AssignmentNotFound, result.Outcome);
        Assert.Equal("active", (await database.Assignments.SingleAsync()).Status);
    }

    [Fact]
    public async Task ReleaseRequiresTheAssignmentToBelongToTheIncidentInThePath()
    {
        var created = await service.AssignAsync("demo-tenant", incidentId, Request(), "demo-operator-01", default);

        var result = await service.ReleaseAsync("demo-tenant", Guid.NewGuid(), created.Assignment!.Id, default);

        Assert.Equal(AssignmentOutcome.AssignmentNotFound, result.Outcome);
    }

    [Fact]
    public async Task ListReturnsOnlyThisIncidentsAssignmentsInAssignmentOrder()
    {
        await service.AssignAsync("demo-tenant", incidentId, Request(id: "demo-responder-01"), "demo-operator-01", default);
        clock.Advance(TimeSpan.FromMinutes(1));
        await service.AssignAsync("demo-tenant", incidentId, Request(id: "demo-responder-02"), "demo-operator-01", default);

        var listed = await service.ListAsync("demo-tenant", incidentId, default);

        Assert.NotNull(listed);
        Assert.Equal(["demo-responder-01", "demo-responder-02"], listed.Select(a => a.AssigneeId));
        Assert.Null(await service.ListAsync("other-tenant", incidentId, default));
    }

    [Fact]
    public async Task GetFindsAnAssignmentOnlyWithinItsTenantAndIncident()
    {
        var created = await service.AssignAsync("demo-tenant", incidentId, Request(), "demo-operator-01", default);
        var id = created.Assignment!.Id;

        Assert.NotNull(await service.GetAsync("demo-tenant", incidentId, id, default));
        Assert.Null(await service.GetAsync("other-tenant", incidentId, id, default));
        Assert.Null(await service.GetAsync("demo-tenant", Guid.NewGuid(), id, default));
    }
}

public sealed class AssignmentContractTests
{
    private static JsonElement LoadSchema()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null
            && !File.Exists(Path.Combine(directory.FullName, "contracts", "models", "assignment.v1.schema.json")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        var path = Path.Combine(directory.FullName, "contracts", "models", "assignment.v1.schema.json");
        return JsonDocument.Parse(File.ReadAllText(path)).RootElement.Clone();
    }

    private static Assignment SampleAssignment(string status = "active", DateTimeOffset? releasedAt = null) => new()
    {
        Id = Guid.NewGuid(),
        TenantId = "demo-tenant",
        IncidentId = Guid.NewGuid(),
        AssigneeType = "user",
        AssigneeId = "demo-responder-01",
        Role = "responder",
        Status = status,
        AssignedAt = DateTimeOffset.Parse("2026-01-15T10:30:00Z"),
        AssignedBy = "demo-operator-01",
        ReleasedAt = releasedAt
    };

    private static JsonElement Serialize(Assignment assignment) =>
        JsonDocument.Parse(JsonSerializer.Serialize(AssignmentResponse.From(assignment), JsonOptions.Web)).RootElement.Clone();

    private static string[] EnumValues(JsonElement schema, params string[] path)
    {
        var node = schema.GetProperty("properties");
        foreach (var segment in path[..^1])
        {
            node = node.GetProperty(segment).GetProperty("properties");
        }

        return node.GetProperty(path[^1]).GetProperty("enum").EnumerateArray().Select(value => value.GetString()!).ToArray();
    }

    [Fact]
    public void ActiveResponseHasExactlyTheRequiredContractFields()
    {
        var schema = LoadSchema();
        var json = Serialize(SampleAssignment());

        var required = schema.GetProperty("required").EnumerateArray().Select(value => value.GetString()).Order();
        Assert.Equal(required, json.EnumerateObject().Select(property => property.Name).Order());
        Assert.Equal(1, json.GetProperty("schemaVersion").GetInt32());
        Assert.Equal(["id", "type"], json.GetProperty("assignee").EnumerateObject().Select(p => p.Name).Order());
    }

    [Fact]
    public void ReleasedResponseAddsReleasedAt()
    {
        var json = Serialize(SampleAssignment("released", DateTimeOffset.Parse("2026-01-15T11:00:00Z")));

        Assert.Equal("released", json.GetProperty("status").GetString());
        Assert.Equal(
            DateTimeOffset.Parse("2026-01-15T11:00:00Z"),
            json.GetProperty("releasedAt").GetDateTimeOffset());
    }

    [Fact]
    public void ApiEnumsMatchTheContract()
    {
        var schema = LoadSchema();

        Assert.Equal(EnumValues(schema, "role").Order(), Assignment.AllowedRoles.Order());
        Assert.Equal(EnumValues(schema, "status").Order(), Assignment.AllowedStatuses.Order());
        Assert.Equal(EnumValues(schema, "assignee", "type").Order(), Assignment.AllowedAssigneeTypes.Order());
    }
}

public sealed class ActorContextTests
{
    [Fact]
    public void ProductionActorComesFromTheSubjectClaimNotAHeader()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers["X-User-Id"] = "spoofed-operator";
        context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "verified-operator")], "test"));

        var actor = ActorContext.FromRequest(context.Request, new ConfigurationBuilder().Build(), isDevelopment: false);

        Assert.Equal("verified-operator", actor);
    }

    [Fact]
    public void ProductionActorRejectsMissingSubject()
    {
        var context = new DefaultHttpContext();
        context.User = new ClaimsPrincipal(new ClaimsIdentity());

        var exception = Assert.Throws<BadHttpRequestException>(
            () => ActorContext.FromRequest(context.Request, new ConfigurationBuilder().Build(), isDevelopment: false));

        Assert.Equal(StatusCodes.Status403Forbidden, exception.StatusCode);
    }

    [Fact]
    public void DevelopmentActorUsesTheLocalHeaderOrADefault()
    {
        var configuration = new ConfigurationBuilder().Build();
        var withHeader = new DefaultHttpContext();
        withHeader.Request.Headers["X-User-Id"] = "local-operator";

        Assert.Equal("local-operator", ActorContext.FromRequest(withHeader.Request, configuration, isDevelopment: true));
        Assert.Equal("local-dev", ActorContext.FromRequest(new DefaultHttpContext().Request, configuration, isDevelopment: true));
    }

    [Fact]
    public void DevelopmentActorRejectsAnOversizedHeader()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers["X-User-Id"] = new string('x', 129);

        var exception = Assert.Throws<BadHttpRequestException>(
            () => ActorContext.FromRequest(context.Request, new ConfigurationBuilder().Build(), isDevelopment: true));

        Assert.Equal(StatusCodes.Status400BadRequest, exception.StatusCode);
    }
}

public sealed class AssignmentSchemaTests
{
    private static string PostgresCreateScript()
    {
        // GenerateCreateScript builds the DDL from the model without opening a connection.
        var options = new DbContextOptionsBuilder<IncidentDbContext>()
            .UseNpgsql("Host=unused;Database=unused")
            .Options;
        using var database = new IncidentDbContext(options);
        return database.Database.GenerateCreateScript();
    }

    [Fact]
    public void PostgresSchemaAllowsOneActiveAssignmentPerAssignee()
    {
        var uniqueIndex = PostgresCreateScript()
            .Split('\n')
            .SingleOrDefault(line => line.StartsWith("CREATE UNIQUE INDEX") && line.Contains("\"Assignments\""));

        Assert.NotNull(uniqueIndex);
        Assert.Contains("(\"TenantId\", \"IncidentId\", \"AssigneeType\", \"AssigneeId\")", uniqueIndex);
        Assert.Contains("WHERE \"Status\" = 'active'", uniqueIndex);
    }

    [Fact]
    public void PostgresSchemaTiesAssignmentsToExistingIncidents()
    {
        var script = PostgresCreateScript();

        Assert.Contains("FOREIGN KEY (\"IncidentId\") REFERENCES \"Incidents\" (\"Id\") ON DELETE RESTRICT", script);
    }
}
