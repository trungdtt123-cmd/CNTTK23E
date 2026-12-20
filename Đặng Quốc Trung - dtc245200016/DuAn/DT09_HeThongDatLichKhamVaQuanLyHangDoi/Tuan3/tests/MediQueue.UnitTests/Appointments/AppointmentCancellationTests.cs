using MediQueue.Domain.Appointments;
using MediQueue.Domain.Common;
using MediQueue.Domain.Scheduling;
using MediQueue.Domain.Queues;

namespace MediQueue.UnitTests.Appointments;

public sealed class AppointmentCancellationTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 4, 0, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Pending_or_waiting_cancellation_releases_one_place_without_changing_capacity(bool waiting)
    {
        var (appointment, slot) = Create();
        if (waiting) appointment.MarkWaiting(Now);
        appointment.Cancel(Now, slot.StartAtUtc);
        slot.ReleasePlace();
        Assert.Equal(AppointmentStatus.Cancelled, appointment.Status);
        Assert.Equal(0, slot.BookedCount);
        Assert.Equal(2, slot.Capacity);
        Assert.Equal(2, slot.RemainingCapacity);
        Assert.Throws<DomainRuleException>(() => appointment.Cancel(Now, slot.StartAtUtc));
        Assert.Throws<DomainRuleException>(() => slot.ReleasePlace());
    }

    [Fact]
    public void Checked_in_appointment_cannot_be_cancelled()
    {
        var (appointment, slot) = Create();
        appointment.CheckIn(Guid.NewGuid(), Now);
        Assert.Throws<DomainRuleException>(() => appointment.Cancel(Now, slot.StartAtUtc));
        Assert.Equal(1, slot.BookedCount);
    }

    [Fact]
    public void Appointment_cannot_be_cancelled_at_slot_start_or_after_serving()
    {
        var (appointment, slot) = Create();
        Assert.Throws<DomainRuleException>(() => appointment.Cancel(slot.StartAtUtc, slot.StartAtUtc));
        appointment.MarkWaiting(Now);
        appointment.StartServing(Now);
        Assert.Throws<DomainRuleException>(() => appointment.Cancel(Now, slot.StartAtUtc));
        appointment.Complete(Now);
        Assert.Throws<DomainRuleException>(() => appointment.Cancel(Now, slot.StartAtUtc));
    }

    [Fact]
    public void No_show_cannot_be_cancelled()
    {
        var (appointment, slot) = Create();
        appointment.MarkWaiting(Now);
        appointment.MarkNoShow(Now);
        Assert.Throws<DomainRuleException>(() => appointment.Cancel(Now, slot.StartAtUtc));
    }

    [Fact]
    public void Cancelling_issued_ticket_keeps_number_and_counter_but_advances_queue_version()
    {
        Guid doctorId = Guid.NewGuid();
        var daily = new DailyQueue(Guid.NewGuid(), doctorId, new(2027, 1, 4));
        int number = daily.IssueNextNumber();
        var ticket = new QueueTicket(Guid.NewGuid(), daily.Id, doctorId, daily.ServiceDate,
            Guid.NewGuid(), number, Now);
        long before = daily.Version;
        ticket.Cancel(Now);
        daily.IncrementVersion();
        Assert.Equal(QueueTicketStatus.Cancelled, ticket.Status);
        Assert.Equal(number, ticket.QueueNumber);
        Assert.Equal(number, daily.LastIssuedNumber);
        Assert.Equal(before + 1, daily.Version);
        Assert.Throws<DomainRuleException>(() => ticket.Cancel(Now));
    }

    private static (Appointment, TimeSlot) Create()
    {
        var slot = new TimeSlot(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Now.AddHours(2), Now.AddHours(3), 2);
        slot.ReservePlace();
        return (new Appointment(Guid.NewGuid(), slot.Id, Guid.NewGuid(), Guid.NewGuid(), Now), slot);
    }
}
