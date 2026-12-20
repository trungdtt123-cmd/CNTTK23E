using System.Text.Json;
using MediQueue.Infrastructure.Persistence.Entities;

namespace MediQueue.Infrastructure.Messaging;

public sealed record OutboxRoute(string Exchange, string RoutingKey);

public static class OutboxRouting
{
    public const string CommandsExchange = "mediqueue.commands";
    public const string EventsExchange = "mediqueue.events";
    public const string DeadLetterExchange = "mediqueue.dead-letter";
    public const string TicketQueue = "mediqueue.queue.ticket-issuance.v1";
    public const string TicketDeadLetterQueue = "mediqueue.queue.ticket-issuance.dlq";
    public const string QueueChangedQueue = "mediqueue.notification.queue-changed.v1";
    public const string AppointmentCancelledQueue = "mediqueue.notification.appointment-cancelled.v1";

    public static OutboxRoute Resolve(string type) => type switch
    {
        "TicketIssuanceRequested" => new(CommandsExchange, "ticket.issue.requested.v1"),
        "QueueChanged" => new(EventsExchange, "queue.changed.v1"),
        "AppointmentCancelled" => new(EventsExchange, "appointment.cancelled.v1"),
        _ => throw new NotSupportedException("Unsupported outbox message type.")
    };

    public static OutboxRoute ValidateAndResolve(OutboxMessage message)
    {
        OutboxRoute route = Resolve(message.Type);
        if (message.Payload.Length > 131072) throw new InvalidDataException("Outbox payload is too large.");
        using JsonDocument json = JsonDocument.Parse(message.Payload);
        if (json.RootElement.ValueKind != JsonValueKind.Object ||
            !json.RootElement.TryGetProperty("MessageId", out JsonElement messageId) ||
            messageId.ValueKind != JsonValueKind.String ||
            !Guid.TryParse(messageId.GetString(), out Guid parsedMessageId) || parsedMessageId != message.Id ||
            !json.RootElement.TryGetProperty("CorrelationId", out JsonElement correlationId) ||
            correlationId.ValueKind != JsonValueKind.String ||
            !Guid.TryParse(correlationId.GetString(), out Guid parsedCorrelationId) || parsedCorrelationId != message.CorrelationId ||
            !json.RootElement.TryGetProperty("Version", out JsonElement version) ||
            version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out int parsedVersion) || parsedVersion < 1)
            throw new InvalidDataException("Outbox payload metadata is invalid.");
        return route;
    }
}
