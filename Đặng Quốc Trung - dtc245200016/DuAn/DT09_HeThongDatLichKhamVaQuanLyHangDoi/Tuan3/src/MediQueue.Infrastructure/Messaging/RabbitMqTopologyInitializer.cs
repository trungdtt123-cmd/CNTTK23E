using RabbitMQ.Client;

namespace MediQueue.Infrastructure.Messaging;

public static class RabbitMqTopologyInitializer
{
    public static async Task DeclareAsync(IChannel channel, CancellationToken ct)
    {
        await channel.ExchangeDeclareAsync(OutboxRouting.CommandsExchange, ExchangeType.Direct,
            durable: true, autoDelete: false, arguments: null, cancellationToken: ct);
        await channel.ExchangeDeclareAsync(OutboxRouting.EventsExchange, ExchangeType.Topic,
            durable: true, autoDelete: false, arguments: null, cancellationToken: ct);
        await channel.ExchangeDeclareAsync(OutboxRouting.DeadLetterExchange, ExchangeType.Direct,
            durable: true, autoDelete: false, arguments: null, cancellationToken: ct);
        await channel.QueueDeclareAsync(OutboxRouting.TicketDeadLetterQueue, durable: true,
            exclusive: false, autoDelete: false, arguments: null, cancellationToken: ct);
        await channel.QueueBindAsync(OutboxRouting.TicketDeadLetterQueue,
            OutboxRouting.DeadLetterExchange, "ticket.issue.failed.v1", arguments: null,
            noWait: false, cancellationToken: ct);
        await DeclareQueueAsync(channel, OutboxRouting.TicketQueue, OutboxRouting.CommandsExchange,
            "ticket.issue.requested.v1", ct, new Dictionary<string, object?>
            {
                ["x-dead-letter-exchange"] = OutboxRouting.DeadLetterExchange,
                ["x-dead-letter-routing-key"] = "ticket.issue.failed.v1"
            });
        await DeclareQueueAsync(channel, OutboxRouting.QueueChangedQueue, OutboxRouting.EventsExchange,
            "queue.changed.v1", ct);
        await DeclareQueueAsync(channel, OutboxRouting.AppointmentCancelledQueue, OutboxRouting.EventsExchange,
            "appointment.cancelled.v1", ct);
    }

    private static async Task DeclareQueueAsync(IChannel channel, string queue, string exchange,
        string routingKey, CancellationToken ct, IDictionary<string, object?>? arguments = null)
    {
        await channel.QueueDeclareAsync(queue, durable: true, exclusive: false,
            autoDelete: false, arguments: arguments, cancellationToken: ct);
        await channel.QueueBindAsync(queue, exchange, routingKey, arguments: null, noWait: false,
            cancellationToken: ct);
    }
}
