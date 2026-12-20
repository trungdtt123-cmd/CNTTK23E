using System.Text.Json;
using MediQueue.Contracts.Appointments;

namespace MediQueue.Infrastructure.Messaging;

public sealed class TicketIssuancePermanentException(string reason) : Exception(reason);

public static class TicketIssuanceMessageParser
{
    public const string ConsumerName = "MediQueue.Queue.Worker.TicketIssuance.v1";
    public const int MaxPayloadBytes = 131072;

    public static TicketIssuanceRequested Parse(ReadOnlyMemory<byte> body, string? type,
        string? propertyMessageId, string? propertyCorrelationId,
        string? contentType, string? contentEncoding)
    {
        if (body.IsEmpty || body.Length > MaxPayloadBytes)
            throw new TicketIssuancePermanentException("Ticket request body is empty or too large.");
        if (type != nameof(TicketIssuanceRequested))
            throw new TicketIssuancePermanentException("Unsupported message type.");
        if (!string.Equals(contentType, "application/json", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(contentEncoding, "utf-8", StringComparison.OrdinalIgnoreCase))
            throw new TicketIssuancePermanentException("Unsupported message content type or encoding.");
        TicketIssuanceRequested message;
        try
        {
            message = JsonSerializer.Deserialize<TicketIssuanceRequested>(body.Span)
                ?? throw new TicketIssuancePermanentException("Ticket request body is null.");
        }
        catch (JsonException ex)
        {
            throw new TicketIssuancePermanentException($"Ticket request JSON is malformed: {ex.GetType().Name}");
        }
        if (message.Version != 1 || message.MessageId == Guid.Empty ||
            message.AppointmentId == Guid.Empty || message.DoctorId == Guid.Empty ||
            message.CorrelationId == Guid.Empty || message.ServiceDate == default ||
            message.OccurredAtUtc == default || message.OccurredAtUtc.Offset != TimeSpan.Zero ||
            !Guid.TryParse(propertyMessageId, out Guid id) || id != message.MessageId ||
            !Guid.TryParse(propertyCorrelationId, out Guid correlationId) ||
            correlationId != message.CorrelationId)
            throw new TicketIssuancePermanentException("Ticket request metadata is invalid.");
        return message;
    }
}
