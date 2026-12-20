using MediQueue.Contracts.Appointments;
using MediQueue.Infrastructure.Messaging;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace MediQueue.Queue.Worker;

public sealed class Worker(
    IServiceScopeFactory scopes,
    IOptions<QueueWorkerOptions> workerOptions,
    IOptions<RabbitMqOptions> rabbitOptions,
    ILogger<Worker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        QueueWorkerOptions config = workerOptions.Value;
        if (!config.WorkerEnabled)
        {
            logger.LogInformation("MediQueue ticket consumer is disabled");
            return;
        }
        RabbitMqOptions rabbit = rabbitOptions.Value;
        if (string.IsNullOrWhiteSpace(rabbit.UserName) || string.IsNullOrWhiteSpace(rabbit.Password) ||
            (!rabbit.UseTls && rabbit.HostName is not "localhost" and not "127.0.0.1" and not "::1"))
            throw new InvalidOperationException("Queue Worker requires credentials and TLS for non-loopback hosts.");

        logger.LogInformation("Ticket consumer starting on {Queue}", OutboxRouting.TicketQueue);
        int failures = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ConsumeAsync(config, rabbit, stoppingToken);
                failures = 0;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                failures = Math.Min(failures + 1, 6);
                logger.LogWarning("Ticket consumer connection ended: {FailureType}", ex.GetType().Name);
            }
            TimeSpan delay = TimeSpan.FromSeconds(Math.Min(60,
                config.InitialConnectionRetryDelay.TotalSeconds * Math.Pow(2, failures)));
            try { await Task.Delay(delay, stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
        logger.LogInformation("Ticket consumer stopped");
    }

    private async Task ConsumeAsync(QueueWorkerOptions config, RabbitMqOptions rabbit, CancellationToken ct)
    {
        var factory = new ConnectionFactory
        {
            HostName = rabbit.HostName,
            Port = rabbit.Port,
            VirtualHost = rabbit.VirtualHost,
            UserName = rabbit.UserName!,
            Password = rabbit.Password!,
            RequestedConnectionTimeout = rabbit.ConnectionTimeout,
            RequestedHeartbeat = rabbit.RequestedHeartbeat,
            AutomaticRecoveryEnabled = false
        };
        factory.Ssl.Enabled = rabbit.UseTls;
        await using IConnection connection = await factory.CreateConnectionAsync("MediQueue.Queue.Worker", ct);
        await using IChannel channel = await connection.CreateChannelAsync(
            new CreateChannelOptions(publisherConfirmationsEnabled: true,
                publisherConfirmationTrackingEnabled: true), ct);
        await RabbitMqTopologyInitializer.DeclareAsync(channel, ct);
        await channel.BasicQosAsync(0, config.PrefetchCount, global: false, cancellationToken: ct);
        logger.LogInformation("Ticket consumer connected to vhost {VirtualHost}", rabbit.VirtualHost);

        var reconnect = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            byte[] body = delivery.Body.ToArray();
            try { await ProcessDeliveryAsync(channel, delivery, body, config, ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
            catch (Exception ex)
            {
                logger.LogWarning("Ticket delivery {DeliveryTag} was not acknowledged: {FailureType}",
                    delivery.DeliveryTag, ex.GetType().Name);
                reconnect.TrySetResult();
            }
        };
        string tag = await channel.BasicConsumeAsync(OutboxRouting.TicketQueue,
            autoAck: false, consumer: consumer, cancellationToken: ct);
        logger.LogInformation("Ticket consumer registered with tag {ConsumerTag}", tag);
        while (!ct.IsCancellationRequested && channel.IsOpen && connection.IsOpen && !reconnect.Task.IsCompleted)
            await Task.Delay(TimeSpan.FromSeconds(1), ct);
        if (channel.IsOpen)
        {
            try { await channel.BasicCancelAsync(tag, cancellationToken: CancellationToken.None); }
            catch (Exception ex) { logger.LogDebug("Consumer cancellation: {FailureType}", ex.GetType().Name); }
        }
    }

    private async Task ProcessDeliveryAsync(IChannel channel, BasicDeliverEventArgs delivery,
        byte[] body, QueueWorkerOptions config, CancellationToken ct)
    {
        TicketIssuanceRequested message;
        try
        {
            message = TicketIssuanceMessageParser.Parse(body, delivery.BasicProperties.Type,
                delivery.BasicProperties.MessageId, delivery.BasicProperties.CorrelationId,
                delivery.BasicProperties.ContentType, delivery.BasicProperties.ContentEncoding);
        }
        catch (TicketIssuancePermanentException ex)
        {
            await DeadLetterThenAckAsync(channel, delivery, body, ex.Message, ct);
            return;
        }
        logger.LogInformation("Ticket message {MessageId} received for appointment {AppointmentId}",
            message.MessageId, message.AppointmentId);
        int failures = 0;
        int integrityFailures = 0;
        while (!ct.IsCancellationRequested && channel.IsOpen)
        {
            try
            {
                using IServiceScope scope = scopes.CreateScope();
                ITicketIssuanceProcessor processor = scope.ServiceProvider.GetRequiredService<ITicketIssuanceProcessor>();
                TicketIssuanceResult result = await processor.ProcessAsync(message, ct);
                await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, cancellationToken: ct);
                logger.LogInformation("Ticket message {MessageId} acknowledged after {Outcome}",
                    message.MessageId, result.Outcome);
                return;
            }
            catch (TicketIssuancePermanentException ex)
            {
                await DeadLetterThenAckAsync(channel, delivery, body, ex.Message, ct);
                return;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (DbUpdateException ex) when (ex.InnerException is SqlException sql &&
                sql.Number is 2601 or 2627 or 547)
            {
                integrityFailures++;
                if (integrityFailures >= config.MaxImmediateRetries)
                {
                    await DeadLetterThenAckAsync(channel, delivery, body,
                        "Persistent SQL integrity conflict after fresh transaction retries.", ct);
                    return;
                }
                logger.LogWarning("Ticket message {MessageId} hit SQL integrity conflict {SqlNumber}; re-read in a fresh scope",
                    message.MessageId, sql.Number);
                await Task.Delay(ProcessingDelay(config, integrityFailures), ct);
            }
            catch (Exception ex)
            {
                if (!channel.IsOpen) throw;
                failures = Math.Min(failures + 1, config.MaxImmediateRetries);
                TimeSpan delay = ProcessingDelay(config, failures);
                logger.LogWarning("Ticket message {MessageId} processing failed with {FailureType}; retry after {DelaySeconds}s",
                    message.MessageId, ex.GetType().Name, delay.TotalSeconds);
                await Task.Delay(delay, ct);
            }
        }
        throw new InvalidOperationException("Ticket channel closed before acknowledgment.");
    }

    private static TimeSpan ProcessingDelay(QueueWorkerOptions config, int failures) =>
        TimeSpan.FromSeconds(Math.Min(60,
            config.ProcessingRetryDelay.TotalSeconds * Math.Pow(2, failures - 1)));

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
        await channel.BasicPublishAsync(OutboxRouting.DeadLetterExchange, "ticket.issue.failed.v1",
            mandatory: true, basicProperties: properties, body: body, cancellationToken: ct);
        logger.LogWarning("Ticket message {MessageId} sent to DLQ: {Reason}",
            delivery.BasicProperties.MessageId, reason);
        await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, cancellationToken: ct);
    }
}
