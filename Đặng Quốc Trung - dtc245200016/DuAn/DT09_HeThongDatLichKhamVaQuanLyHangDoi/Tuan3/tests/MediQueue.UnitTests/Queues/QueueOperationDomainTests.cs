using MediQueue.Domain.Appointments;
using MediQueue.Domain.Common;
using MediQueue.Domain.Queues;

namespace MediQueue.UnitTests.Queues;

public sealed class QueueOperationDomainTests
{
    [Fact]
    public void Check_in_preserves_first_arrival_and_does_not_change_waiting_status()
    {
        var appointment = NewAppointment();
        DateTimeOffset first = new(2026, 12, 21, 1, 0, 0, TimeSpan.Zero);
        Guid receptionist = Guid.NewGuid();
        appointment.MarkWaiting(first);

        appointment.CheckIn(receptionist, first.AddMinutes(1));
        appointment.CheckIn(Guid.NewGuid(), first.AddMinutes(2));

        Assert.Equal(AppointmentStatus.Waiting, appointment.Status);
        Assert.Equal(first.AddMinutes(1), appointment.CheckedInAtUtc);
        Assert.Equal(receptionist, appointment.CheckedInByUserId);
    }

    [Fact]
    public void Appointment_and_ticket_follow_same_terminal_paths()
    {
        DateTimeOffset now = new(2026, 12, 21, 1, 0, 0, TimeSpan.Zero);
        var appointment = NewAppointment();
        var ticket = NewTicket(appointment.Id);
        appointment.MarkWaiting(now);
        appointment.StartServing(now.AddMinutes(1));
        ticket.StartServing(now.AddMinutes(1));
        appointment.Complete(now.AddMinutes(2));
        ticket.Complete(now.AddMinutes(2));
        Assert.Equal(AppointmentStatus.Completed, appointment.Status);
        Assert.Equal(QueueTicketStatus.Completed, ticket.Status);
        Assert.Throws<DomainRuleException>(() => ticket.MarkNoShow(now.AddMinutes(3)));

        var absent = NewAppointment();
        var absentTicket = NewTicket(absent.Id);
        absent.MarkWaiting(now);
        absent.MarkNoShow(now.AddMinutes(1));
        absentTicket.MarkNoShow(now.AddMinutes(1));
        Assert.Equal(AppointmentStatus.NoShow, absent.Status);
        Assert.Equal(QueueTicketStatus.NoShow, absentTicket.Status);
        Assert.Throws<DomainRuleException>(() => absent.StartServing(now.AddMinutes(2)));
    }

    private static Appointment NewAppointment() =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            new DateTimeOffset(2026, 12, 20, 1, 0, 0, TimeSpan.Zero));

    private static QueueTicket NewTicket(Guid appointmentId) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2026, 12, 21),
            appointmentId, 1, DateTimeOffset.UtcNow);
}
