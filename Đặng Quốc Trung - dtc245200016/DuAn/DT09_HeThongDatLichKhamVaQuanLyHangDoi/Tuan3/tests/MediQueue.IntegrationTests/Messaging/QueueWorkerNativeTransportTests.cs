using System.Text;
using System.Text.Json;
using MediQueue.Contracts.Appointments;
using MediQueue.Infrastructure.Messaging;
using MediQueue.Infrastructure.Persistence.Entities;
using MediQueue.Queue.Worker;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace MediQueue.IntegrationTests.Messaging;

[CollectionDefinition("RabbitMQ native isolated tests", DisableParallelization = true)]
public sealed class RabbitMqNativeCollection;

[Collection("RabbitMQ native isolated tests")]
public sealed class QueueWorkerNativeTransportTests
{
    [RabbitNativeFact]
    public async Task Worker_consumes_and_acks_synthetic_ticket_request_in_test_vhost()
    {
        RabbitMqOptions rabbit = Options();
        var fake = new FakeProcessor();
        using ServiceProvider services = Services(fake);
        using var worker = new Worker(services.GetRequiredService<IServiceScopeFactory>(),
            Microsoft.Extensions.Options.Options.Create(new QueueWorkerOptions
            {
                WorkerEnabled = true,
                InitialConnectionRetryDelay = TimeSpan.FromSeconds(1)
            }),
            Microsoft.Extensions.Options.Options.Create(rabbit), NullLogger<Worker>.Instance);
        await worker.StartAsync(CancellationToken.None);
        try
        {
            TicketIssuanceRequested message = Request();
            await PublishAsync(rabbit, message);
            TicketIssuanceResult result = await fake.Completion.Task.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.Equal(TicketIssuanceOutcome.Issued, result.Outcome);
            Assert.Equal(message.AppointmentId, result.AppointmentId);
            await Task.Delay(300);
        }
        finally { await worker.StopAsync(CancellationToken.None); }
        await AssertQueueEmptyAsync(rabbit, OutboxRouting.TicketQueue);
    }

    [RabbitNativeFact]
    public async Task Malformed_message_is_confirmed_to_dlq_before_original_ack()
    {
        RabbitMqOptions rabbit = Options();
        var fake = new FakeProcessor();
        using ServiceProvider services = Services(fake);
        using var worker = new Worker(services.GetRequiredService<IServiceScopeFactory>(),
            Microsoft.Extensions.Options.Options.Create(new QueueWorkerOptions
            {
                WorkerEnabled = true,
                InitialConnectionRetryDelay = TimeSpan.FromSeconds(1)
            }),
            Microsoft.Extensions.Options.Options.Create(rabbit), NullLogger<Worker>.Instance);
        await worker.StartAsync(CancellationToken.None);
        Guid id = Guid.NewGuid();
        byte[] body = Encoding.UTF8.GetBytes("{broken-json");
        try
        {
            ConnectionFactory factory = Factory(rabbit);
            await using IConnection connection = await factory.CreateConnectionAsync();
            await using IChannel channel = await connection.CreateChannelAsync(
                new CreateChannelOptions(publisherConfirmationsEnabled: true,
                    publisherConfirmationTrackingEnabled: true));
            await RabbitMqTopologyInitializer.DeclareAsync(channel, CancellationToken.None);
            await channel.BasicPublishAsync(OutboxRouting.CommandsExchange, "ticket.issue.requested.v1",
                mandatory: true, basicProperties: new BasicProperties
                {
                    MessageId = id.ToString("D"),
                    Type = nameof(TicketIssuanceRequested),
                    ContentType = "application/json",
                    DeliveryMode = DeliveryModes.Persistent
                }, body: body);

            BasicGetResult? dead = null;
            for (int i = 0; i < 40 && dead is null; i++)
            {
                await Task.Delay(250);
                dead = await channel.BasicGetAsync(OutboxRouting.TicketDeadLetterQueue, autoAck: false);
            }
            Assert.NotNull(dead);
            Assert.Equal(id.ToString("D"), dead.BasicProperties.MessageId);
            Assert.Equal(body, dead.Body.ToArray());
            await channel.BasicAckAsync(dead.DeliveryTag, multiple: false);
            Assert.Equal(0, fake.Calls);
        }
        finally { await worker.StopAsync(CancellationToken.None); }
        await AssertQueueEmptyAsync(rabbit, OutboxRouting.TicketQueue);
    }

    [RabbitNativeFact]
    public async Task Temporary_handler_failure_retries_with_backoff_before_ack()
    {
        RabbitMqOptions rabbit = Options();
        var fake = new FakeProcessor { FailuresRemaining = 1 };
        using ServiceProvider services = Services(fake);
        using var worker = new Worker(services.GetRequiredService<IServiceScopeFactory>(),
            Microsoft.Extensions.Options.Options.Create(new QueueWorkerOptions
            {
                WorkerEnabled = true,
                InitialConnectionRetryDelay = TimeSpan.FromSeconds(1),
                ProcessingRetryDelay = TimeSpan.FromSeconds(1)
            }),
            Microsoft.Extensions.Options.Options.Create(rabbit), NullLogger<Worker>.Instance);
        await worker.StartAsync(CancellationToken.None);
        try
        {
            await PublishAsync(rabbit, Request());
            await fake.FirstAttempt.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.False(fake.Completion.Task.IsCompleted);
            await fake.Completion.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(2, fake.Calls);
            await Task.Delay(300);
        }
        finally { await worker.StopAsync(CancellationToken.None); }
        await AssertQueueEmptyAsync(rabbit, OutboxRouting.TicketQueue);
    }

    [RabbitNativeFact]
    public async Task Shutdown_before_processing_finishes_redelivers_unacked_message()
    {
        RabbitMqOptions rabbit = Options();
        var fake = new FakeProcessor { BlockUntilCancelled = true };
        using ServiceProvider services = Services(fake);
        using var worker = new Worker(services.GetRequiredService<IServiceScopeFactory>(),
            Microsoft.Extensions.Options.Options.Create(new QueueWorkerOptions
            {
                WorkerEnabled = true,
                InitialConnectionRetryDelay = TimeSpan.FromSeconds(1)
            }),
            Microsoft.Extensions.Options.Options.Create(rabbit), NullLogger<Worker>.Instance);
        await worker.StartAsync(CancellationToken.None);
        TicketIssuanceRequested message = Request();
        await PublishAsync(rabbit, message);
        await fake.FirstAttempt.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await worker.StopAsync(CancellationToken.None);

        ConnectionFactory factory = Factory(rabbit);
        await using IConnection connection = await factory.CreateConnectionAsync();
        await using IChannel channel = await connection.CreateChannelAsync();
        BasicGetResult? redelivered = null;
        for (int i = 0; i < 40 && redelivered is null; i++)
        {
            await Task.Delay(250);
            redelivered = await channel.BasicGetAsync(OutboxRouting.TicketQueue, autoAck: false);
        }
        Assert.NotNull(redelivered);
        Assert.Equal(message.MessageId.ToString("D"), redelivered.BasicProperties.MessageId);
        await channel.BasicAckAsync(redelivered.DeliveryTag, multiple: false);
    }

    private static ServiceProvider Services(FakeProcessor fake) => new ServiceCollection()
        .AddSingleton(fake)
        .AddScoped<ITicketIssuanceProcessor>(sp => sp.GetRequiredService<FakeProcessor>())
        .BuildServiceProvider();

    private static RabbitMqOptions Options() => new()
    {
        HostName = "127.0.0.1",
        Port = 5673,
        VirtualHost = "mediqueue-test",
        UserName = Environment.GetEnvironmentVariable("MEDIQUEUE_RABBIT_TEST_USER"),
        Password = Environment.GetEnvironmentVariable("MEDIQUEUE_RABBIT_TEST_PASSWORD")
    };

    private static ConnectionFactory Factory(RabbitMqOptions options) => new()
    {
        HostName = options.HostName,
        Port = options.Port,
        VirtualHost = options.VirtualHost,
        UserName = options.UserName ?? "",
        Password = options.Password ?? ""
    };

    private static TicketIssuanceRequested Request() => new(Guid.NewGuid(), Guid.NewGuid(),
        Guid.NewGuid(), new DateOnly(2026, 12, 21), DateTimeOffset.UtcNow, Guid.NewGuid());

    private static async Task PublishAsync(RabbitMqOptions options, TicketIssuanceRequested message)
    {
        await using var manager = new RabbitMqConnectionManager(
            Microsoft.Extensions.Options.Options.Create(options), NullLogger<RabbitMqConnectionManager>.Instance);
        await using var publisher = new RabbitMqMessagePublisher(manager,
            Microsoft.Extensions.Options.Options.Create(options), NullLogger<RabbitMqMessagePublisher>.Instance);
        await publisher.PublishAsync(new OutboxMessage(message.MessageId, nameof(TicketIssuanceRequested),
            JsonSerializer.Serialize(message), message.OccurredAtUtc, message.CorrelationId), CancellationToken.None);
    }

    private static async Task AssertQueueEmptyAsync(RabbitMqOptions options, string queue)
    {
        ConnectionFactory factory = Factory(options);
        await using IConnection connection = await factory.CreateConnectionAsync();
        await using IChannel channel = await connection.CreateChannelAsync();
        BasicGetResult? result = await channel.BasicGetAsync(queue, autoAck: false);
        if (result is not null) await channel.BasicNackAsync(result.DeliveryTag, multiple: false, requeue: true);
        Assert.Null(result);
    }

    private sealed class FakeProcessor : ITicketIssuanceProcessor
    {
        public int Calls { get; private set; }
        public int FailuresRemaining { get; set; }
        public bool BlockUntilCancelled { get; set; }
        public TaskCompletionSource FirstAttempt { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<TicketIssuanceResult> Completion { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<TicketIssuanceResult> ProcessAsync(TicketIssuanceRequested message, CancellationToken ct)
        {
            Calls++;
            FirstAttempt.TrySetResult();
            if (BlockUntilCancelled) await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            if (FailuresRemaining > 0)
            {
                FailuresRemaining--;
                throw new TimeoutException("Synthetic transient failure.");
            }
            var result = new TicketIssuanceResult(TicketIssuanceOutcome.Issued, message.AppointmentId, 1);
            Completion.TrySetResult(result);
            return result;
        }
    }
}
