using System.Text;
using System.Text.Json;
using MediQueue.Infrastructure.Messaging;
using MediQueue.Infrastructure.Persistence.Entities;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace MediQueue.IntegrationTests.Messaging;

[Collection("RabbitMQ native isolated tests")]
public sealed class RabbitMqNativeTests
{
    [RabbitNativeFact]
    public async Task Real_broker_declares_topology_and_confirms_three_synthetic_messages()
    {
        RabbitMqOptions options = TestOptions();
        await using var connections = new RabbitMqConnectionManager(Options.Create(options),
            NullLogger<RabbitMqConnectionManager>.Instance);
        await using var publisher = new RabbitMqMessagePublisher(connections, Options.Create(options),
            NullLogger<RabbitMqMessagePublisher>.Instance);
        IConnection connection = await connections.GetAsync(CancellationToken.None);
        await using IChannel inspector = await connection.CreateChannelAsync();

        await RabbitMqTopologyInitializer.DeclareAsync(inspector, CancellationToken.None);

        foreach ((string type, string queue) in new[]
        {
            ("TicketIssuanceRequested", OutboxRouting.TicketQueue),
            ("QueueChanged", OutboxRouting.QueueChangedQueue),
            ("AppointmentCancelled", OutboxRouting.AppointmentCancelledQueue)
        })
        {
            QueueDeclareOk existing = await inspector.QueueDeclarePassiveAsync(queue);
            Assert.Equal((uint)0, existing.MessageCount);
            OutboxMessage message = Message(type);
            await publisher.PublishAsync(message, CancellationToken.None);
            // The test vhost is dedicated to this suite; it never consumes production queues.
            BasicGetResult? delivery = await inspector.BasicGetAsync(queue, autoAck: false);
            Assert.NotNull(delivery);
            try
            {
                Assert.Equal(message.Id.ToString("D"), delivery.BasicProperties.MessageId);
                Assert.Equal("application/json", delivery.BasicProperties.ContentType);
                Assert.Equal(DeliveryModes.Persistent, delivery.BasicProperties.DeliveryMode);
                using JsonDocument payload = JsonDocument.Parse(delivery.Body);
                Assert.Equal(message.Id, payload.RootElement.GetProperty("MessageId").GetGuid());
                Assert.Equal(message.CorrelationId, payload.RootElement.GetProperty("CorrelationId").GetGuid());
            }
            finally { await inspector.BasicAckAsync(delivery.DeliveryTag, multiple: false); }
        }

        await RabbitMqTopologyInitializer.DeclareAsync(inspector, CancellationToken.None);
        await RabbitMqTopologyInitializer.DeclareAsync(inspector, CancellationToken.None);
        Assert.True(inspector.IsOpen);
    }

    [RabbitNativeFact]
    public async Task Mandatory_return_is_not_mistaken_for_publisher_confirmation()
    {
        RabbitMqOptions options = TestOptions();
        var factory = Factory(options);
        await using IConnection connection = await factory.CreateConnectionAsync();
        await using IChannel channel = await connection.CreateChannelAsync(
            new CreateChannelOptions(publisherConfirmationsEnabled: true,
                publisherConfirmationTrackingEnabled: true));
        await RabbitMqTopologyInitializer.DeclareAsync(channel, CancellationToken.None);
        await Assert.ThrowsAsync<PublishReturnException>(async () => await channel.BasicPublishAsync(
            OutboxRouting.CommandsExchange, $"test.unroutable.{Guid.NewGuid():N}", mandatory: true,
            basicProperties: new BasicProperties { MessageId = Guid.NewGuid().ToString("D") },
            body: Encoding.UTF8.GetBytes("{}")));
    }

    [RabbitNativeFact]
    public async Task Wrong_password_and_unavailable_port_fail_without_publishing()
    {
        RabbitMqOptions options = TestOptions();
        ConnectionFactory wrong = Factory(options);
        wrong.Password = Guid.NewGuid().ToString("N");
        await Assert.ThrowsAnyAsync<Exception>(() => wrong.CreateConnectionAsync());

        ConnectionFactory unreachable = Factory(options);
        unreachable.Port = 5674;
        unreachable.RequestedConnectionTimeout = TimeSpan.FromSeconds(2);
        await Assert.ThrowsAnyAsync<Exception>(() => unreachable.CreateConnectionAsync());

        ConnectionFactory wrongVhost = Factory(options);
        wrongVhost.VirtualHost = "mediqueue";
        wrongVhost.AutomaticRecoveryEnabled = false;
        await Assert.ThrowsAnyAsync<Exception>(async () =>
        {
            await using IConnection connection = await wrongVhost.CreateConnectionAsync();
            await using IChannel channel = await connection.CreateChannelAsync();
            await channel.QueueDeclarePassiveAsync(OutboxRouting.TicketQueue);
        });
    }

    private static RabbitMqOptions TestOptions() => new()
    {
        HostName = "127.0.0.1",
        Port = 5673,
        VirtualHost = "mediqueue-test",
        UserName = Environment.GetEnvironmentVariable("MEDIQUEUE_RABBIT_TEST_USER"),
        Password = Environment.GetEnvironmentVariable("MEDIQUEUE_RABBIT_TEST_PASSWORD"),
        DispatcherEnabled = true
    };

    private static ConnectionFactory Factory(RabbitMqOptions options) => new()
    {
        HostName = options.HostName,
        Port = options.Port,
        VirtualHost = options.VirtualHost,
        UserName = options.UserName ?? string.Empty,
        Password = options.Password ?? string.Empty,
        RequestedConnectionTimeout = TimeSpan.FromSeconds(3)
    };

    private static OutboxMessage Message(string type)
    {
        Guid id = Guid.NewGuid(), correlation = Guid.NewGuid();
        string json = JsonSerializer.Serialize(new { MessageId = id, CorrelationId = correlation, Version = 1 });
        return new OutboxMessage(id, type, json, DateTimeOffset.UtcNow, correlation);
    }
}

public sealed class RabbitNativeFactAttribute : FactAttribute
{
    public RabbitNativeFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("MEDIQUEUE_RABBIT_TEST_APPROVED") != "1" ||
            string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("MEDIQUEUE_RABBIT_TEST_USER")) ||
            string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("MEDIQUEUE_RABBIT_TEST_PASSWORD")))
        {
            Skip = "Requires the dedicated native mediqueue-test vhost and explicit opt-in credentials.";
        }
    }
}
