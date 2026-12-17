using Confluent.Kafka;
using Microsoft.EntityFrameworkCore;
using System.Data.Common;

namespace PulseMesh.Api;

public sealed class OutboxPublisher : BackgroundService
{
    public const int BatchSize = 25;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<OutboxPublisher> _logger;
    private readonly IProducer<string, string> _producer;

    public OutboxPublisher(
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        ILogger<OutboxPublisher> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _producer = new ProducerBuilder<string, string>(new ProducerConfig
        {
            BootstrapServers = configuration["Kafka:BootstrapServers"] ?? "localhost:9092",
            Acks = Acks.All,
            EnableIdempotence = true
        }).Build();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = _scopeFactory.CreateAsyncScope();
                var database = scope.ServiceProvider.GetRequiredService<IncidentDbContext>();
                var claimed = await PublishBatchAsync(database, SendAsync, stoppingToken);
                if (claimed == 0)
                {
                    await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
                }
            }
            catch (ProduceException<string, string> exception)
            {
                _logger.LogWarning(exception, "Outbox publish failed; messages will be retried.");
                await DelayBeforeRetryAsync(stoppingToken);
            }
            catch (Exception exception) when (IsDatabaseFailure(exception))
            {
                _logger.LogWarning(exception, "Outbox database access failed; messages will be retried.");
                await DelayBeforeRetryAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    /// <summary>
    /// Publishes one batch and returns how many messages it claimed. Safe to run in several replicas:
    /// row locks, held until the batch is saved, keep other publishers away from the claimed messages.
    /// If the process dies first, PostgreSQL drops the locks and the messages are published again.
    /// </summary>
    public static async Task<int> PublishBatchAsync(
        IncidentDbContext database,
        Func<OutboxMessage, CancellationToken, Task> send,
        CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);

        // Only the oldest unpublished message of each key can be claimed. With SKIP LOCKED alone, a
        // second publisher could skip a locked message and send a later one of the same key first.
        var claimed = await database.OutboxMessages
            .FromSql($"""
                SELECT message.*
                FROM "OutboxMessages" AS message
                WHERE message."PublishedAt" IS NULL
                  AND NOT EXISTS (
                      SELECT 1
                      FROM "OutboxMessages" AS earlier
                      WHERE earlier."PublishedAt" IS NULL
                        AND earlier."Topic" = message."Topic"
                        AND earlier."Key" = message."Key"
                        AND (earlier."OccurredAt", earlier."Id") < (message."OccurredAt", message."Id"))
                ORDER BY message."OccurredAt", message."Id"
                LIMIT {BatchSize}
                FOR UPDATE OF message SKIP LOCKED
                """)
            .ToListAsync(cancellationToken);

        try
        {
            foreach (var message in claimed)
            {
                await send(message, cancellationToken);
                message.PublishedAt = DateTimeOffset.UtcNow;
            }
        }
        finally
        {
            // Also after a failed send or a shutdown: save what was sent, so it is not sent again.
            await database.SaveChangesAsync(CancellationToken.None);
            await transaction.CommitAsync(CancellationToken.None);
        }

        return claimed.Count;
    }

    /// <summary>
    /// True for failures the publish loop retries. EF Core wraps a transient PostgreSQL error, such as
    /// a lost connection, in an InvalidOperationException; uncaught, it would stop the whole API.
    /// </summary>
    public static bool IsDatabaseFailure(Exception exception) =>
        exception is DbException or DbUpdateException
        || (exception is InvalidOperationException && exception.InnerException is DbException or DbUpdateException);

    private Task SendAsync(OutboxMessage message, CancellationToken cancellationToken) =>
        _producer.ProduceAsync(
            message.Topic,
            new Message<string, string> { Key = message.Key, Value = message.Payload },
            cancellationToken);

    private static async Task DelayBeforeRetryAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    public override void Dispose()
    {
        _producer.Flush(TimeSpan.FromSeconds(5));
        _producer.Dispose();
        base.Dispose();
    }
}
