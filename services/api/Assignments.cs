using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace PulseMesh.Api;

/// <summary>
/// A user or team assigned to one incident in one tenant.
/// Mirrors <c>contracts/models/assignment.v1.schema.json</c>.
/// </summary>
public sealed class Assignment
{
    public const int MaxIdentifierLength = 128;
    public static readonly string[] AllowedAssigneeTypes = ["user", "team"];
    public static readonly string[] AllowedRoles = ["incident_commander", "responder", "observer"];
    public static readonly string[] AllowedStatuses = ["active", "released"];

    public Guid Id { get; set; }
    public string TenantId { get; set; } = "";
    public Guid IncidentId { get; set; }
    public string AssigneeType { get; set; } = "";
    public string AssigneeId { get; set; } = "";
    public string Role { get; set; } = "";
    public string Status { get; set; } = "";
    public DateTimeOffset AssignedAt { get; set; }
    public string AssignedBy { get; set; } = "";
    public DateTimeOffset? ReleasedAt { get; set; }
}

public sealed record AssigneeRequest(string? Type, string? Id);

public sealed record CreateAssignmentRequest(AssigneeRequest? Assignee, string? Role)
{
    public Dictionary<string, string[]> Validate()
    {
        var errors = new Dictionary<string, string[]>();
        if (Assignee is null)
        {
            errors["assignee"] = ["Assignee is required."];
        }
        else
        {
            if (Assignee.Type is null
                || !Assignment.AllowedAssigneeTypes.Contains(Assignee.Type.Trim(), StringComparer.OrdinalIgnoreCase))
            {
                errors["assignee.type"] = ["Assignee type must be user or team."];
            }

            if (string.IsNullOrWhiteSpace(Assignee.Id) || Assignee.Id.Trim().Length > Assignment.MaxIdentifierLength)
            {
                errors["assignee.id"] = ["Assignee id is required and must be at most 128 characters."];
            }
        }

        if (Role is null || !Assignment.AllowedRoles.Contains(Role.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            errors["role"] = ["Role must be incident_commander, responder, or observer."];
        }

        return errors;
    }
}

public sealed record AssigneeResponse(string Type, string Id);

/// <summary>The API shape of an assignment, matching the v1 contract field for field.</summary>
public sealed record AssignmentResponse(
    int SchemaVersion,
    Guid AssignmentId,
    string TenantId,
    Guid IncidentId,
    AssigneeResponse Assignee,
    string Role,
    string Status,
    DateTimeOffset AssignedAt,
    string AssignedBy,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? ReleasedAt)
{
    public static AssignmentResponse From(Assignment assignment) => new(
        1,
        assignment.Id,
        assignment.TenantId,
        assignment.IncidentId,
        new AssigneeResponse(assignment.AssigneeType, assignment.AssigneeId),
        assignment.Role,
        assignment.Status,
        assignment.AssignedAt,
        assignment.AssignedBy,
        assignment.ReleasedAt);
}

public enum AssignmentOutcome
{
    Created,
    Released,
    Invalid,
    IncidentNotFound,
    AssignmentNotFound,
    Conflict
}

public sealed record AssignmentResult(
    AssignmentOutcome Outcome,
    Assignment? Assignment = null,
    Dictionary<string, string[]>? Errors = null,
    string? Message = null);

public sealed class AssignmentService(IncidentDbContext database, TimeProvider clock)
{
    public async Task<AssignmentResult> AssignAsync(
        string tenantId,
        Guid incidentId,
        CreateAssignmentRequest request,
        string assignedBy,
        CancellationToken cancellationToken)
    {
        var errors = request.Validate();
        if (errors.Count > 0)
        {
            return new AssignmentResult(AssignmentOutcome.Invalid, Errors: errors);
        }

        if (!await IncidentExistsAsync(tenantId, incidentId, cancellationToken))
        {
            return new AssignmentResult(AssignmentOutcome.IncidentNotFound);
        }

        var assigneeType = request.Assignee!.Type!.Trim().ToLowerInvariant();
        var assigneeId = request.Assignee.Id!.Trim();
        if (await database.Assignments.AnyAsync(
                existing => existing.TenantId == tenantId
                    && existing.IncidentId == incidentId
                    && existing.AssigneeType == assigneeType
                    && existing.AssigneeId == assigneeId
                    && existing.Status == "active",
                cancellationToken))
        {
            return AlreadyAssigned();
        }

        var assignment = new Assignment
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            IncidentId = incidentId,
            AssigneeType = assigneeType,
            AssigneeId = assigneeId,
            Role = request.Role!.Trim().ToLowerInvariant(),
            Status = "active",
            AssignedAt = clock.GetUtcNow(),
            AssignedBy = assignedBy
        };
        database.Assignments.Add(assignment);
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation
        })
        {
            // A concurrent request assigned the same assignee first; the partial unique index caught it.
            database.Entry(assignment).State = EntityState.Detached;
            return AlreadyAssigned();
        }

        return new AssignmentResult(AssignmentOutcome.Created, assignment);
    }

    public async Task<AssignmentResult> ReleaseAsync(
        string tenantId,
        Guid incidentId,
        Guid assignmentId,
        CancellationToken cancellationToken)
    {
        var assignment = await GetAsync(tenantId, incidentId, assignmentId, cancellationToken);
        if (assignment is null)
        {
            return new AssignmentResult(AssignmentOutcome.AssignmentNotFound);
        }

        if (assignment.Status != "active")
        {
            return new AssignmentResult(
                AssignmentOutcome.Conflict, assignment, Message: "The assignment is already released.");
        }

        assignment.Status = "released";
        assignment.ReleasedAt = clock.GetUtcNow();
        try
        {
            // Status is a concurrency token, so the UPDATE matches only while the row is still active.
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // A concurrent request released it first; keep its release time.
            database.Entry(assignment).State = EntityState.Detached;
            return new AssignmentResult(AssignmentOutcome.Conflict, Message: "The assignment is already released.");
        }

        return new AssignmentResult(AssignmentOutcome.Released, assignment);
    }

    /// <summary>Returns null when the incident does not exist in this tenant.</summary>
    public async Task<IReadOnlyList<Assignment>?> ListAsync(
        string tenantId,
        Guid incidentId,
        CancellationToken cancellationToken)
    {
        if (!await IncidentExistsAsync(tenantId, incidentId, cancellationToken))
        {
            return null;
        }

        return await database.Assignments
            .Where(assignment => assignment.TenantId == tenantId && assignment.IncidentId == incidentId)
            .OrderBy(assignment => assignment.AssignedAt)
            .ThenBy(assignment => assignment.Id)
            .ToListAsync(cancellationToken);
    }

    public Task<Assignment?> GetAsync(
        string tenantId,
        Guid incidentId,
        Guid assignmentId,
        CancellationToken cancellationToken) =>
        database.Assignments.FirstOrDefaultAsync(
            assignment => assignment.Id == assignmentId
                && assignment.TenantId == tenantId
                && assignment.IncidentId == incidentId,
            cancellationToken);

    private Task<bool> IncidentExistsAsync(string tenantId, Guid incidentId, CancellationToken cancellationToken) =>
        database.Incidents.AnyAsync(
            incident => incident.Id == incidentId && incident.TenantId == tenantId,
            cancellationToken);

    private static AssignmentResult AlreadyAssigned() =>
        new(AssignmentOutcome.Conflict, Message: "This assignee already has an active assignment on the incident.");
}

/// <summary>Resolves who is making a request, for audit fields such as <c>assignedBy</c>.</summary>
public static class ActorContext
{
    public static string FromRequest(HttpRequest request, IConfiguration configuration, bool isDevelopment)
    {
        var actor = isDevelopment
            ? request.Headers["X-User-Id"].FirstOrDefault() ?? "local-dev"
            : request.HttpContext.User.FindFirst(
                configuration["Authentication:SubjectClaim"] ?? "sub")?.Value;

        if (string.IsNullOrWhiteSpace(actor) || actor.Length > Assignment.MaxIdentifierLength)
        {
            var message = isDevelopment
                ? "X-User-Id must be between 1 and 128 characters."
                : "A valid subject claim is required.";
            throw new BadHttpRequestException(
                message,
                isDevelopment ? StatusCodes.Status400BadRequest : StatusCodes.Status403Forbidden);
        }

        return actor;
    }
}
