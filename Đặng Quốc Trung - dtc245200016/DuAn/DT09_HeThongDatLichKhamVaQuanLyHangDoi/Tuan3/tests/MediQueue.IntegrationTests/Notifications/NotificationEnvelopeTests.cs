using System.Text;
using System.Text.Json;
using MediQueue.Contracts.Appointments;
using MediQueue.Notification.Service;

namespace MediQueue.IntegrationTests.Notifications;

public sealed class NotificationEnvelopeTests
{
    private static readonly Guid Id = Guid.NewGuid();
    private static readonly Guid Correlation = Guid.NewGuid();
    private static readonly Guid Appointment = Guid.NewGuid();
    private static readonly Guid Doctor = Guid.NewGuid();
    private static readonly DateOnly Date = new(2026, 12, 21);

    [Fact]
    public void Queue_changed_from_existing_producer_is_accepted()
    {
        var payload = new QueueChangedEvent(Id, Appointment, Doctor, Date, 4, 12,
            DateTimeOffset.UtcNow, Correlation);
        Assert.Equal(payload, NotificationEnvelopeParser.Parse(JsonSerializer.SerializeToUtf8Bytes(payload),
            NotificationTopology.QueueChangedQueue, "QueueChanged", Id.ToString("D"), Correlation.ToString("D"),
            "application/json", "utf-8"));
    }

    [Fact]
    public void Cancellation_from_existing_producer_is_accepted()
    {
        var payload = new AppointmentCancelledEvent(Id, Appointment, Doctor, Date,
            DateTimeOffset.UtcNow, Correlation);
        Assert.Equal(payload, NotificationEnvelopeParser.Parse(JsonSerializer.SerializeToUtf8Bytes(payload),
            NotificationTopology.AppointmentCancelledQueue, "AppointmentCancelled",
            Id.ToString("D"), Correlation.ToString("D"), "application/json", "utf-8"));
    }

    [Theory]
    [InlineData("QueueChanged", "application/json", "utf-8", false, false)]
    [InlineData("Other", "application/json", "utf-8", true, false)]
    [InlineData("QueueChanged", "text/plain", "utf-8", true, false)]
    [InlineData("QueueChanged", "application/json", "ascii", true, false)]
    [InlineData("QueueChanged", "application/json", "utf-8", true, true)]
    public void Invalid_envelope_is_rejected(string type, string contentType, string encoding,
        bool wrongId, bool wrongCorrelation)
    {
        var payload = new QueueChangedEvent(Id, Appointment, Doctor, Date, 4, 12,
            DateTimeOffset.UtcNow, Correlation);
        if (!wrongId && !wrongCorrelation && type == "QueueChanged" &&
            contentType == "application/json" && encoding == "utf-8")
        {
            Assert.NotNull(NotificationEnvelopeParser.Parse(JsonSerializer.SerializeToUtf8Bytes(payload),
                NotificationTopology.QueueChangedQueue, type, Id.ToString("D"), Correlation.ToString("D"),
                contentType, encoding));
            return;
        }
        Assert.Throws<InvalidNotificationException>(() => NotificationEnvelopeParser.Parse(
            JsonSerializer.SerializeToUtf8Bytes(payload), NotificationTopology.QueueChangedQueue,
            type, wrongId ? Guid.NewGuid().ToString("D") : Id.ToString("D"),
            wrongCorrelation ? Guid.NewGuid().ToString("D") : Correlation.ToString("D"),
            contentType, encoding));
    }

    [Fact]
    public void Malformed_utf8_oversize_and_unsupported_version_are_rejected()
    {
        void Reject(byte[] body) => Assert.Throws<InvalidNotificationException>(() =>
            NotificationEnvelopeParser.Parse(body, NotificationTopology.QueueChangedQueue,
                "QueueChanged", Id.ToString("D"), Correlation.ToString("D"), "application/json", "utf-8"));
        Reject(Encoding.UTF8.GetBytes("{"));
        Reject([0xff, 0xfe]);
        Reject(new byte[NotificationEnvelopeParser.MaxPayloadBytes + 1]);
        Reject(JsonSerializer.SerializeToUtf8Bytes(new QueueChangedEvent(Id, Appointment, Doctor, Date,
            4, 12, DateTimeOffset.UtcNow, Correlation, 2)));
    }
}
