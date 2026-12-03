using Microsoft.EntityFrameworkCore;

namespace PulseMesh.Api;

public sealed class IncidentDbContext(DbContextOptions<IncidentDbContext> options) : DbContext(options)
{
    public DbSet<Incident> Incidents => Set<Incident>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<Assignment> Assignments => Set<Assignment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Incident>(entity =>
        {
            entity.HasKey(incident => incident.Id);
            entity.HasIndex(incident => new { incident.TenantId, incident.CreatedAt });
            entity.Property(incident => incident.Title).HasMaxLength(160).IsRequired();
            entity.Property(incident => incident.Description).HasMaxLength(10000).IsRequired();
            entity.Property(incident => incident.Severity).HasMaxLength(16).IsRequired();
            entity.Property(incident => incident.Status).HasMaxLength(24).IsRequired();
            entity.Property(incident => incident.TenantId).HasMaxLength(128).IsRequired();
        });

        modelBuilder.Entity<Assignment>(entity =>
        {
            entity.HasKey(assignment => assignment.Id);
            entity.HasIndex(assignment => new { assignment.TenantId, assignment.IncidentId, assignment.AssignedAt });
            // At most one active assignment per assignee per incident, even under concurrent requests.
            entity.HasIndex(assignment => new
                {
                    assignment.TenantId,
                    assignment.IncidentId,
                    assignment.AssigneeType,
                    assignment.AssigneeId
                })
                .IsUnique()
                .HasFilter("\"Status\" = 'active'");
            entity.HasOne<Incident>()
                .WithMany()
                .HasForeignKey(assignment => assignment.IncidentId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.Property(assignment => assignment.TenantId).HasMaxLength(128).IsRequired();
            entity.Property(assignment => assignment.AssigneeType).HasMaxLength(16).IsRequired();
            entity.Property(assignment => assignment.AssigneeId).HasMaxLength(128).IsRequired();
            entity.Property(assignment => assignment.Role).HasMaxLength(32).IsRequired();
            // Concurrency token: a release updates the row only while it is still active.
            entity.Property(assignment => assignment.Status).HasMaxLength(16).IsRequired().IsConcurrencyToken();
            entity.Property(assignment => assignment.AssignedBy).HasMaxLength(128).IsRequired();
        });

        modelBuilder.Entity<OutboxMessage>(entity =>
        {
            entity.HasKey(message => message.Id);
            entity.HasIndex(message => new { message.PublishedAt, message.OccurredAt });
            entity.Property(message => message.Topic).HasMaxLength(249).IsRequired();
            entity.Property(message => message.Key).HasMaxLength(128).IsRequired();
            entity.Property(message => message.Payload).IsRequired();
        });
    }
}

public sealed class Incident
{
    public static readonly string[] AllowedSeverities = ["low", "medium", "high", "critical"];

    public Guid Id { get; set; }
    public string TenantId { get; set; } = "";
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Severity { get; set; } = "";
    public string Status { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class OutboxMessage
{
    public Guid Id { get; set; }
    public string Topic { get; set; } = "";
    public string Key { get; set; } = "";
    public string Payload { get; set; } = "";
    public DateTimeOffset OccurredAt { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
}
