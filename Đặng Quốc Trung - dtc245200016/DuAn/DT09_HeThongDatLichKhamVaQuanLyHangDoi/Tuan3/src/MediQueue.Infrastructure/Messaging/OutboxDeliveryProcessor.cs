using MediQueue.Infrastructure.Persistence.Entities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MediQueue.Infrastructure.Messaging;

public sealed class OutboxDeliveryProcessor(
    IOutboxMessagePublisher publisher,
    IOptions<RabbitMqOptions> options,
    TimeProvider clock,
    ILogger<OutboxDeliveryProcessor> logger)
{
    public async Task ProcessAsync(OutboxMessage message,
        Func<CancellationToken, Task> saveAsync, CancellationToken ct)
    {
        try { await publisher.PublishAsync(message, ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            bool permanent = ex is NotSupportedException or InvalidDataException or System.Text.Json.JsonException;
            string reason = permanent ? "InvalidOutboxMessage" : ex is TimeoutException or OperationCanceledException
                ? "PublisherConfirmationTimeout" : "BrokerPublishFailed";
            message.RecordFailure(reason, OutboxRetryPolicy.NextAttempt(clock.GetUtcNow(),
                message.RetryCount, options.Value.RetryDelay, permanent));
            await saveAsync(ct);
            logger.LogWarning("Outbox message {MessageId} was not confirmed; retry scheduled. Reason: {Reason}",
                message.Id, reason);
            return;
        }
        message.MarkPublished(clock.GetUtcNow());
        // A failed save leaves the SQL row pending: a later cycle may republish with the same MessageId.
        await saveAsync(ct);
    }
}
