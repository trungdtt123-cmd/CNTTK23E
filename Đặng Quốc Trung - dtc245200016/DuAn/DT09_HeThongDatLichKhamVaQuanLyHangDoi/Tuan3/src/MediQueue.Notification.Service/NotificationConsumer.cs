using MediQueue.Contracts.Appointments;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace MediQueue.Notification.Service;

public sealed class NotificationConsumer(IOptions<NotificationOptions> options,
    RealtimeDispatcher dispatcher, NotificationConsumerState state,
    ILogger<NotificationConsumer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        NotificationOptions config = options.Value;
        if (!config.ConsumerEnabled) { state.Set("Disabled"); return; }
        int failures = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                state.Set("Connecting");
                await ConsumeAsync(config, stoppingToken);
                failures = 0;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                failures = Math.Min(failures + 1, 6);
                state.Set("Reconnecting");
                logger.LogWarning("Notification consumer disconnected: {FailureType}", ex.GetType().Name);
            }
            try { await Task.Delay(TimeSpan.FromSeconds(Math.Min(60, config.RetrySeconds * Math.Pow(2, failures - 1))), stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
        state.Set("Stopped");
    }

    private async Task ConsumeAsync(NotificationOptions config, CancellationToken ct)
    {
        var factory = new ConnectionFactory
        {
            HostName = config.HostName,
            Port = config.Port,
            VirtualHost = config.VirtualHost,
            UserName = config.UserName!,
            Password = config.Password!,
            AutomaticRecoveryEnabled = false,
            RequestedHeartbeat = TimeSpan.FromSeconds(30)
        };
        factory.Ssl.Enabled = config.UseTls;
        await using IConnection connection = await factory.CreateConnectionAsync("MediQueue.Notification.Service", ct);
        await using IChannel queueChannel = await NewChannelAsync(connection, config, ct);
        await using IChannel cancelChannel = await NewChannelAsync(connection, config, ct);
        await queueChannel.QueueDeclarePassiveAsync(NotificationTopology.QueueChangedQueue, ct);
        await cancelChannel.QueueDeclarePassiveAsync(NotificationTopology.AppointmentCancelledQueue, ct);
        var reconnect = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        string queueTag = await StartAsync(queueChannel, NotificationTopology.QueueChangedQueue, config, reconnect, ct);
        string cancelTag = await StartAsync(cancelChannel, NotificationTopology.AppointmentCancelledQueue, config, reconnect, ct);
        state.Set("Connected");
        while (!ct.IsCancellationRequested && connection.IsOpen && queueChannel.IsOpen && cancelChannel.IsOpen &&
            !reconnect.Task.IsCompleted)
            await Task.Delay(1000, ct);
        if (queueChannel.IsOpen) await queueChannel.BasicCancelAsync(queueTag, cancellationToken: CancellationToken.None);
        if (cancelChannel.IsOpen) await cancelChannel.BasicCancelAsync(cancelTag, cancellationToken: CancellationToken.None);
    }

    private static async Task<IChannel> NewChannelAsync(IConnection connection, NotificationOptions options, CancellationToken ct)
    {
        IChannel channel = await connection.CreateChannelAsync(new CreateChannelOptions(
            publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true), ct);
        await channel.BasicQosAsync(0, options.PrefetchCount, global: false, cancellationToken: ct);
        return channel;
    }

    private Task<string> StartAsync(IChannel channel, string queue, NotificationOptions options,
        TaskCompletionSource reconnect, CancellationToken ct)
    {
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            byte[] body = delivery.Body.ToArray();
            try { await ProcessAsync(channel, queue, delivery, body, options, ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
            catch (Exception ex)
            {
                logger.LogWarning("Notification delivery {MessageId} unacked: {FailureType}",
                    delivery.BasicProperties.MessageId, ex.GetType().Name);
                reconnect.TrySetResult();
            }
        };
        return channel.BasicConsumeAsync(queue, autoAck: false, consumer: consumer, cancellationToken: ct);
    }

    private async Task ProcessAsync(IChannel channel, string queue, BasicDeliverEventArgs delivery,
        byte[] body, NotificationOptions options, CancellationToken ct)
    {
        object message;
        try
        {
            message = NotificationEnvelopeParser.Parse(body, queue, delivery.BasicProperties.Type,
                delivery.BasicProperties.MessageId, delivery.BasicProperties.CorrelationId,
                delivery.BasicProperties.ContentType, delivery.BasicProperties.ContentEncoding);
        }
        catch (InvalidNotificationException ex)
        {
            await DeadLetterThenAckAsync(channel, delivery, body, ex.Message, ct);
            return;
        }
        int failures = 0;
        while (channel.IsOpen && !ct.IsCancellationRequested)
        {
            try
            {
                if (message is QueueChangedEvent changed) await dispatcher.QueueChangedAsync(changed, ct);
                else await dispatcher.AppointmentCancelledAsync((AppointmentCancelledEvent)message, ct);
                await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, cancellationToken: ct);
                logger.LogInformation("Notification {MessageId} ({EventType}) acknowledged",
                    delivery.BasicProperties.MessageId, delivery.BasicProperties.Type);
                return;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                failures = Math.Min(failures + 1, 6);
                logger.LogWarning("Notification {MessageId} retry {Attempt}: {FailureType}",
                    delivery.BasicProperties.MessageId, failures, ex.GetType().Name);
                await Task.Delay(TimeSpan.FromSeconds(Math.Min(60, options.RetrySeconds * Math.Pow(2, failures - 1))), ct);
            }
        }
        throw new InvalidOperationException("Notification channel closed before ACK.");
    }

    private async Task DeadLetterThenAckAsync(IChannel channel, BasicDeliverEventArgs delivery,
        byte[] body, string reason, CancellationToken ct)
    {
        var properties = new BasicProperties
        {
            ContentType = delivery.BasicProperties.ContentType,
            ContentEncoding = delivery.BasicProperties.ContentEncoding,
            MessageId = delivery.BasicProperties.MessageId,
            CorrelationId = delivery.BasicProperties.CorrelationId,
            Type = delivery.BasicProperties.Type,
            DeliveryMode = DeliveryModes.Persistent
        };
        bool returned = false;
        AsyncEventHandler<BasicReturnEventArgs> onReturn = (_, _) => { returned = true; return Task.CompletedTask; };
        channel.BasicReturnAsync += onReturn;
        try
        {
            await channel.BasicPublishAsync(NotificationTopology.DeadLetterExchange,
                NotificationTopology.FailedRoutingKey, mandatory: true,
                basicProperties: properties, body: body, cancellationToken: ct);
            if (returned) throw new InvalidOperationException("Notification DLQ route is not bound.");
            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, cancellationToken: ct);
            logger.LogWarning("Invalid notification {MessageId} sent to DLQ: {Reason}",
                delivery.BasicProperties.MessageId, reason);
        }
        finally { channel.BasicReturnAsync -= onReturn; }
    }
}
