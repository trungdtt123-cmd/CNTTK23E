using MediQueue.Domain.Appointments;
using MediQueue.Domain.Queues;

namespace MediQueue.UnitTests.Queues;

public sealed class QueueIssuanceRulesTests
{
    [Fact]
    public void Numbers_start_at_one_and_never_reuse_cancelled_ticket_number()
    {
        Guid doctor = Guid.NewGuid();
        DateOnly date = new(2026, 12, 21);
        var queue = new DailyQueue(Guid.NewGuid(), doctor, date);
        int first = queue.IssueNextNumber();
        var ticket = new QueueTicket(Guid.NewGuid(), queue.Id, doctor, date,
            Guid.NewGuid(), first, DateTimeOffset.UtcNow);
        ticket.Cancel(DateTimeOffset.UtcNow);

        Assert.Equal(1, first);
        Assert.Equal(2, queue.IssueNextNumber());
        Assert.Equal(2, queue.LastIssuedNumber);
        Assert.Equal(2, queue.Version);
        Assert.Equal("001", ticket.DisplayNumber);
    }

    [Fact]
    public void Doctor_and_service_date_have_independent_counters()
    {
        Guid doctor = Guid.NewGuid();
        var today = new DailyQueue(Guid.NewGuid(), doctor, new DateOnly(2026, 12, 21));
        var tomorrow = new DailyQueue(Guid.NewGuid(), doctor, new DateOnly(2026, 12, 22));
        var otherDoctor = new DailyQueue(Guid.NewGuid(), Guid.NewGuid(), today.ServiceDate);

        Assert.Equal(1, today.IssueNextNumber());
        Assert.Equal(2, today.IssueNextNumber());
        Assert.Equal(1, tomorrow.IssueNextNumber());
        Assert.Equal(1, otherDoctor.IssueNextNumber());
    }

    [Fact]
    public void Appointment_only_transitions_from_pending_to_waiting()
    {
        var appointment = new Appointment(Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow);
        appointment.MarkWaiting(DateTimeOffset.UtcNow);
        Assert.Equal(AppointmentStatus.Waiting, appointment.Status);
        Assert.ThrowsAny<Exception>(() => appointment.MarkWaiting(DateTimeOffset.UtcNow));
        Assert.Null(appointment.CheckedInAtUtc);
    }
}
