using System.Text;
using System.Text.Json;
using MediQueue.Contracts.Appointments;

namespace MediQueue.Notification.Service;

public sealed class InvalidNotificationException(string reason) : Exception(reason);

public static class NotificationEnvelopeParser
{
    public const int MaxPayloadBytes = 131072;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static object Parse(ReadOnlyMemory<byte> body, string queue, string? type,
        string? messageId, string? correlationId, string? contentType, string? contentEncoding)
    {
        if (body.IsEmpty || body.Length > MaxPayloadBytes)
            throw new InvalidNotificationException("Invalid notification payload size.");
        if (!string.Equals(contentType, "application/json", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(contentEncoding, "utf-8", StringComparison.OrdinalIgnoreCase))
            throw new InvalidNotificationException("Unsupported notification encoding.");
        string json;
        try { json = StrictUtf8.GetString(body.Span); }
        catch (DecoderFallbackException) { throw new InvalidNotificationException("Invalid UTF-8 payload."); }
        try
        {
            if (queue == NotificationTopology.QueueChangedQueue && type == "QueueChanged")
            {
                var value = JsonSerializer.Deserialize<QueueChangedEvent>(json);
                if (value is null || value.Version != 1 || value.QueueVersion < 1 ||
                    value.QueueNumber < 1 || value.DoctorId == Guid.Empty || value.AppointmentId == Guid.Empty ||
                    !ValidCommon(value.MessageId, value.CorrelationId, value.ServiceDate,
                        value.OccurredAtUtc, messageId, correlationId))
                    throw new InvalidNotificationException("QueueChanged metadata is invalid.");
                return value;
            }
            if (queue == NotificationTopology.AppointmentCancelledQueue && type == "AppointmentCancelled")
            {
                var value = JsonSerializer.Deserialize<AppointmentCancelledEvent>(json);
                if (value is null || value.Version != 1 || value.DoctorId == Guid.Empty ||
                    value.AppointmentId == Guid.Empty ||
                    !ValidCommon(value.MessageId, value.CorrelationId, value.ServiceDate,
                        value.OccurredAtUtc, messageId, correlationId))
                    throw new InvalidNotificationException("AppointmentCancelled metadata is invalid.");
                return value;
            }
            throw new InvalidNotificationException("Unsupported notification type or queue.");
        }
        catch (JsonException) { throw new InvalidNotificationException("Malformed notification JSON."); }
    }

    private static bool ValidCommon(Guid id, Guid correlation, DateOnly date, DateTimeOffset occurred,
        string? propertyId, string? propertyCorrelation) =>
        id != Guid.Empty && correlation != Guid.Empty && date != default &&
        occurred != default && occurred.Offset == TimeSpan.Zero &&
        Guid.TryParse(propertyId, out Guid headerId) && headerId == id &&
        Guid.TryParse(propertyCorrelation, out Guid headerCorrelation) && headerCorrelation == correlation;
}

public static class NotificationTopology
{
    public const string QueueChangedQueue = "mediqueue.notification.queue-changed.v1";
    public const string AppointmentCancelledQueue = "mediqueue.notification.appointment-cancelled.v1";
    public const string DeadLetterExchange = "mediqueue.dead-letter";
    public const string FailedRoutingKey = "notification.failed.v1";
}
