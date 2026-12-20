using System.Text;
using MediQueue.Infrastructure.Persistence.Entities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace MediQueue.Infrastructure.Messaging;

public interface IOutboxMessagePublisher
{
    Task PublishAsync(OutboxMessage message, CancellationToken ct);
}

public sealed class RabbitMqMessagePublisher(
    RabbitMqConnectionManager connections,
    IOptions<RabbitMqOptions> options,
    ILogger<RabbitMqMessagePublisher> logger) : IOutboxMessagePublisher, IAsyncDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private IChannel? channel;

    public async Task PublishAsync(OutboxMessage message, CancellationToken ct)
    {
        OutboxRoute route = OutboxRouting.ValidateAndResolve(message);
        await gate.WaitAsync(ct);
        try
        {
            if (channel?.IsOpen != true)
            {
                if (channel is not null) await channel.DisposeAsync();
                IConnection connection = await connections.GetAsync(ct);
                channel = await connection.CreateChannelAsync(
                    new CreateChannelOptions(publisherConfirmationsEnabled: true,
                        publisherConfirmationTrackingEnabled: true), ct);
                await RabbitMqTopologyInitializer.DeclareAsync(channel, ct);
                logger.LogInformation("MediQueue RabbitMQ topology declared");
            }
            var properties = new BasicProperties
            {
                ContentType = "application/json",
                ContentEncoding = "utf-8",
                DeliveryMode = DeliveryModes.Persistent,
                MessageId = message.Id.ToString("D"),
                CorrelationId = message.CorrelationId.ToString("D"),
                Type = message.Type
            };
            bool returned = false;
            AsyncEventHandler<BasicReturnEventArgs> onReturn = (_, args) =>
            {
                if (args.BasicProperties.MessageId == properties.MessageId) returned = true;
                return Task.CompletedTask;
            };
            channel.BasicReturnAsync += onReturn;
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(options.Value.PublisherConfirmTimeout);
                try
                {
                    await channel.BasicPublishAsync(route.Exchange, route.RoutingKey, mandatory: true,
                        basicProperties: properties, body: Encoding.UTF8.GetBytes(message.Payload),
                        cancellationToken: timeout.Token);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                { throw new TimeoutException("RabbitMQ publisher confirmation timed out."); }
                if (returned) throw new InvalidOperationException("RabbitMQ returned an unroutable message.");
                logger.LogInformation("Outbox message {MessageId} confirmed by RabbitMQ", message.Id);
            }
            finally { channel.BasicReturnAsync -= onReturn; }
        }
        catch
        {
            if (channel is not null) await channel.DisposeAsync();
            channel = null;
            throw;
        }
        finally { gate.Release(); }
    }

    public async ValueTask DisposeAsync()
    {
        await gate.WaitAsync();
        try { if (channel is not null) await channel.DisposeAsync(); }
        finally { gate.Release(); gate.Dispose(); }
    }
}
