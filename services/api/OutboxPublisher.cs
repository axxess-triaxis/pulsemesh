using Confluent.Kafka;
using Microsoft.EntityFrameworkCore;

namespace PulseMesh.Api;

public sealed class OutboxPublisher : BackgroundService
{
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
                var pending = await database.OutboxMessages
                    .Where(message => message.PublishedAt == null)
                    .OrderBy(message => message.OccurredAt)
                    .Take(25)
                    .ToListAsync(stoppingToken);

                if (pending.Count == 0)
                {
                    await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
                    continue;
                }

                foreach (var message in pending)
                {
                    await _producer.ProduceAsync(
                        message.Topic,
                        new Message<string, string> { Key = message.Key, Value = message.Payload },
                        stoppingToken);
                    message.PublishedAt = DateTimeOffset.UtcNow;
                }

                await database.SaveChangesAsync(stoppingToken);
            }
            catch (ProduceException<string, string> exception)
            {
                _logger.LogWarning(exception, "Outbox publish failed; messages will be retried.");
                await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
            }
        }
    }

    public override void Dispose()
    {
        _producer.Flush(TimeSpan.FromSeconds(5));
        _producer.Dispose();
        base.Dispose();
    }
}
