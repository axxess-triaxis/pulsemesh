using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PulseMesh.Api;
using Xunit;

namespace PulseMesh.Api.Tests;

/// <summary>
/// A test that needs a real PostgreSQL server, because the EF in-memory provider has no row locks.
/// It is skipped when no server is configured, except in CI, where a missing server is a failure.
/// </summary>
public sealed class PostgresFactAttribute : FactAttribute
{
    public const string Variable = "PULSEMESH_TEST_POSTGRES";

    public PostgresFactAttribute()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(Variable))
            && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CI")))
        {
            Skip = $"Set {Variable} to a PostgreSQL connection string to run this test.";
        }
    }
}

public sealed class OutboxPublisherTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Start = DateTimeOffset.Parse("2026-01-15T10:30:00Z");
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private DbContextOptions<IncidentDbContext>? options;

    public async Task InitializeAsync()
    {
        var server = Environment.GetEnvironmentVariable(PostgresFactAttribute.Variable);
        Assert.False(string.IsNullOrEmpty(server), $"{PostgresFactAttribute.Variable} is not set.");
        var connection = new NpgsqlConnectionStringBuilder(server)
        {
            // Each test gets its own database. No pooling, so a killed connection is never reused.
            Database = $"outbox_test_{Guid.NewGuid():N}",
            Pooling = false
        };
        options = new DbContextOptionsBuilder<IncidentDbContext>().UseNpgsql(connection.ConnectionString).Options;
        await using var database = OpenDatabase();
        await database.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        if (options is not null)
        {
            await using var database = OpenDatabase();
            await database.Database.EnsureDeletedAsync();
        }
    }

    private IncidentDbContext OpenDatabase() => new(options!);

    private async Task SeedAsync(params (string Key, string Payload)[] messages)
    {
        await using var database = OpenDatabase();
        database.OutboxMessages.AddRange(messages.Select((message, index) => new OutboxMessage
        {
            Id = Guid.NewGuid(),
            Topic = "pulsemesh.incidents.v1",
            Key = message.Key,
            Payload = message.Payload,
            OccurredAt = Start.AddSeconds(index)
        }));
        await database.SaveChangesAsync();
    }

    private async Task<int> PublishAsync(
        Func<OutboxMessage, CancellationToken, Task> send,
        CancellationToken cancellationToken = default)
    {
        await using var database = OpenDatabase();
        return await OutboxPublisher.PublishBatchAsync(database, send, cancellationToken);
    }

    private async Task<string[]> PendingAsync()
    {
        await using var database = OpenDatabase();
        return await database.OutboxMessages
            .Where(message => message.PublishedAt == null)
            .OrderBy(message => message.OccurredAt)
            .Select(message => message.Payload)
            .ToArrayAsync();
    }

    private static Func<OutboxMessage, CancellationToken, Task> RecordIn(ConcurrentQueue<string> sent) =>
        (message, _) =>
        {
            sent.Enqueue(message.Payload);
            return Task.CompletedTask;
        };

    /// <summary>
    /// Runs <paramref name="whileFirstIsSending"/> while a first publisher has read its batch and is
    /// waiting for the broker to acknowledge the first message, then lets that publisher finish.
    /// </summary>
    private async Task OverlapAsync(ConcurrentQueue<string> sent, Func<Task> whileFirstIsSending)
    {
        var sending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var acknowledge = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = PublishAsync(async (message, _) =>
        {
            sending.TrySetResult();
            await acknowledge.Task;
            sent.Enqueue(message.Payload);
        });
        try
        {
            await Task.WhenAny(sending.Task, first).WaitAsync(Timeout);
            Assert.True(sending.Task.IsCompleted, "The first publisher stopped before it sent a message.");
            // The timeout fails the test if a publisher waits for another one's row locks.
            await whileFirstIsSending().WaitAsync(Timeout);
        }
        finally
        {
            acknowledge.TrySetResult();
            await first;
        }
    }

    [PostgresFact]
    public async Task TwoPublishersShareTheBacklogWithoutSendingAnEventTwice()
    {
        const int extra = 5;
        var events = Enumerable.Range(0, OutboxPublisher.BatchSize + extra)
            .Select(number => (Key: $"incident-{number}", Payload: $"event-{number:D2}"))
            .ToArray();
        await SeedAsync(events);
        var sent = new ConcurrentQueue<string>();

        // The second publisher takes what the first did not claim, and does not wait for it.
        await OverlapAsync(sent, async () => await PublishAsync(RecordIn(sent)));

        Assert.Equal(events.Select(message => message.Payload), sent.Order());
        Assert.Empty(await PendingAsync());
    }

    [PostgresFact]
    public async Task ASecondPublisherDoesNotOvertakeAnEarlierEventOfTheSameIncident()
    {
        // The later event of incident-0 falls outside the first publisher's batch.
        var events = Enumerable.Range(0, OutboxPublisher.BatchSize)
            .Select(number => (Key: $"incident-{number}", Payload: $"event-{number:D2}"))
            .Append((Key: "incident-0", Payload: "event-00-later"))
            .ToArray();
        await SeedAsync(events);
        var sent = new ConcurrentQueue<string>();

        await OverlapAsync(sent, async () => Assert.Equal(0, await PublishAsync(RecordIn(sent))));

        Assert.Equal(["event-00-later"], await PendingAsync());
        Assert.Equal(1, await PublishAsync(RecordIn(sent)));
        Assert.Equal(["event-00", "event-00-later"], sent.Where(payload => payload.StartsWith("event-00")));
    }

    [PostgresFact]
    public async Task AnEventIsSentAgainWhenThePublisherDiesBeforeItSaves()
    {
        await SeedAsync(("incident-0", "event-00"));
        var sent = new ConcurrentQueue<string>();

        var exception = await Record.ExceptionAsync(() => PublishAsync(async (message, _) =>
        {
            sent.Enqueue(message.Payload);
            await KillOtherConnectionsAsync();
        }));

        Assert.NotNull(exception);
        Assert.True(OutboxPublisher.IsDatabaseFailure(exception), $"The publish loop would stop: {exception}");
        Assert.Equal(["event-00"], await PendingAsync());
        Assert.Equal(1, await PublishAsync(RecordIn(sent)));
        Assert.Equal(["event-00", "event-00"], sent);
        Assert.Empty(await PendingAsync());
    }

    [PostgresFact]
    public async Task AFailedSendKeepsTheEventsThatWereAlreadySent()
    {
        await SeedAsync(("incident-0", "event-00"), ("incident-1", "event-01"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => PublishAsync((message, _) =>
            message.Payload == "event-00"
                ? Task.CompletedTask
                : throw new InvalidOperationException("Synthetic broker failure")));

        Assert.Equal(["event-01"], await PendingAsync());
    }

    [PostgresFact]
    public async Task ShutdownKeepsTheEventsThatWereAlreadySent()
    {
        await SeedAsync(("incident-0", "event-00"), ("incident-1", "event-01"));
        using var shutdown = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => PublishAsync(
            (_, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                shutdown.Cancel();
                return Task.CompletedTask;
            },
            shutdown.Token));

        Assert.Equal(["event-01"], await PendingAsync());
    }

    private async Task KillOtherConnectionsAsync()
    {
        await using var database = OpenDatabase();
        await database.Database.ExecuteSqlRawAsync(
            "SELECT pg_terminate_backend(pid) FROM pg_stat_activity "
            + "WHERE datname = current_database() AND pid <> pg_backend_pid()");
    }
}
