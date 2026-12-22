using System.Data;
using System.Text.Json;
using MediQueue.Contracts.Appointments;
using MediQueue.Domain.Appointments;
using MediQueue.Domain.Common;
using MediQueue.Domain.Queues;
using MediQueue.Domain.Time;
using MediQueue.Infrastructure.Persistence;
using MediQueue.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MediQueue.Infrastructure.Messaging;

public enum TicketIssuanceOutcome { Issued, DuplicateMessage, DuplicateAppointment, Cancelled }

public sealed record TicketIssuanceResult(TicketIssuanceOutcome Outcome, Guid AppointmentId,
    int? QueueNumber = null);

public interface ITicketIssuanceProcessor
{
    Task<TicketIssuanceResult> ProcessAsync(TicketIssuanceRequested message, CancellationToken ct);
}

public sealed class TicketIssuanceProcessor(
    MediQueueDbContext db, TimeProvider clock, ILogger<TicketIssuanceProcessor> logger)
    : ITicketIssuanceProcessor
{
    public async Task<TicketIssuanceResult> ProcessAsync(TicketIssuanceRequested message, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        InboxMessage? inbox = await db.InboxMessages.AsNoTracking().SingleOrDefaultAsync(
            x => x.MessageId == message.MessageId &&
                x.ConsumerName == TicketIssuanceMessageParser.ConsumerName, ct);
        if (inbox is not null)
        {
            logger.LogInformation("Duplicate ticket request {MessageId} ignored", message.MessageId);
            return new(TicketIssuanceOutcome.DuplicateMessage, message.AppointmentId);
        }

        Appointment? appointment = await db.Appointments
            .Include(a => a.TimeSlot)
            .Include(a => a.QueueTicket).ThenInclude(t => t!.DailyQueue)
            .SingleOrDefaultAsync(a => a.Id == message.AppointmentId, ct);
        if (appointment is null)
            throw new TicketIssuancePermanentException("Appointment does not exist.");
        DateOnly date = BusinessTime.GetVietnamServiceDate(appointment.TimeSlot.StartAtUtc);
        Guid doctorId = appointment.TimeSlot.DoctorId;
        if (doctorId != message.DoctorId || date != message.ServiceDate)
            throw new TicketIssuancePermanentException("Ticket request does not match stored appointment slot.");

        DateTimeOffset now = clock.GetUtcNow();
        if (appointment.Status == AppointmentStatus.Cancelled)
        {
            if (appointment.QueueTicket is not null &&
                appointment.QueueTicket.Status != QueueTicketStatus.Cancelled)
                throw new TicketIssuancePermanentException("Cancelled appointment has an active queue ticket.");
            db.InboxMessages.Add(new InboxMessage(message.MessageId,
                TicketIssuanceMessageParser.ConsumerName, now, "Cancelled"));
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            logger.LogInformation("Cancelled appointment {AppointmentId} skipped for message {MessageId}",
                appointment.Id, message.MessageId);
            return new(TicketIssuanceOutcome.Cancelled, appointment.Id);
        }

        if (appointment.QueueTicket is not null)
        {
            QueueTicket existing = appointment.QueueTicket;
            if (existing.DoctorId != doctorId || existing.ServiceDate != date ||
                existing.DailyQueue.DoctorId != doctorId || existing.DailyQueue.ServiceDate != date ||
                !StatusesMatch(appointment.Status, existing.Status))
                throw new TicketIssuancePermanentException("Existing ticket conflicts with appointment state.");
            db.InboxMessages.Add(new InboxMessage(message.MessageId,
                TicketIssuanceMessageParser.ConsumerName, now, "DuplicateAppointment"));
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            logger.LogInformation("Appointment {AppointmentId} already has queue ticket {TicketId}",
                appointment.Id, existing.Id);
            return new(TicketIssuanceOutcome.DuplicateAppointment, appointment.Id, existing.QueueNumber);
        }

        if (appointment.Status != AppointmentStatus.PendingNumber)
            throw new TicketIssuancePermanentException("Appointment state has no ticket and cannot issue one.");

        DailyQueue? queue = await db.DailyQueues.SingleOrDefaultAsync(
            x => x.DoctorId == doctorId && x.ServiceDate == date, ct);
        if (queue is null)
        {
            queue = new DailyQueue(Guid.NewGuid(), doctorId, date);
            db.DailyQueues.Add(queue);
            logger.LogInformation("Daily queue created for doctor {DoctorId} on {ServiceDate}", doctorId, date);
        }

        int number;
        try
        {
            number = queue.IssueNextNumber();
        }
        catch (OverflowException)
        {
            throw new TicketIssuancePermanentException("Daily queue number exceeded Int32 range.");
        }

        var ticket = new QueueTicket(Guid.NewGuid(), queue.Id, doctorId, date,
            appointment.Id, number, now);
        db.QueueTickets.Add(ticket);

        try
        {
            appointment.MarkWaiting(now);
        }
        catch (DomainRuleException)
        {
            throw new TicketIssuancePermanentException("Appointment could not transition to Waiting.");
        }

        Guid eventId = Guid.NewGuid();
        db.OutboxMessages.Add(new OutboxMessage(eventId, "QueueChanged",
            JsonSerializer.Serialize(new QueueChangedEvent(eventId, appointment.Id, doctorId,
                date, number, queue.Version, now, message.CorrelationId)), now, message.CorrelationId));
        db.AuditLogs.Add(new AuditLog(Guid.NewGuid(), null, "QueueTicketIssued", "Appointment",
            appointment.Id.ToString("D"), now,
            JsonSerializer.Serialize(new { DoctorId = doctorId, ServiceDate = date, QueueNumber = number })));
        db.InboxMessages.Add(new InboxMessage(message.MessageId,
            TicketIssuanceMessageParser.ConsumerName, now, "Issued"));

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        logger.LogInformation("Queue ticket {TicketId} issued for appointment {AppointmentId}, doctor {DoctorId}, date {ServiceDate}, number {QueueNumber}, message {MessageId}",
            ticket.Id, appointment.Id, doctorId, date, number, message.MessageId);

        return new(TicketIssuanceOutcome.Issued, appointment.Id, number);
    }

    private static bool StatusesMatch(AppointmentStatus appointment, QueueTicketStatus ticket) =>
        (appointment, ticket) switch
        {
            (AppointmentStatus.Waiting, QueueTicketStatus.Waiting) => true,
            (AppointmentStatus.Serving, QueueTicketStatus.Serving) => true,
            (AppointmentStatus.Completed, QueueTicketStatus.Completed) => true,
            (AppointmentStatus.NoShow, QueueTicketStatus.NoShow) => true,
            _ => false
        };
}
