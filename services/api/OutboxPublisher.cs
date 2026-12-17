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
            catch (DbUpdateException exception)
            {
                _logger.LogWarning(exception, "Outbox database update failed; messages will be retried.");
                await DelayBeforeRetryAsync(stoppingToken);
            }
            catch (DbException exception)
            {
                _logger.LogWarning(exception, "Outbox database read failed; messages will be retried.");
                await DelayBeforeRetryAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    /// <summary>Publishes one batch and returns how many messages it claimed.</summary>
    public static async Task<int> PublishBatchAsync(
        IncidentDbContext database,
        Func<OutboxMessage, CancellationToken, Task> send,
        CancellationToken cancellationToken)
    {
        var pending = await database.OutboxMessages
            .Where(message => message.PublishedAt == null)
            .OrderBy(message => message.OccurredAt)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);

        foreach (var message in pending)
        {
            await send(message, cancellationToken);
            message.PublishedAt = DateTimeOffset.UtcNow;
        }

        await database.SaveChangesAsync(cancellationToken);
        return pending.Count;
    }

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
