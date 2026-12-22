using MediQueue.Contracts.Dashboard;
using MediQueue.Domain.Appointments;
using MediQueue.Domain.Queues;
using MediQueue.Domain.Security;
using MediQueue.Domain.Time;
using MediQueue.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MediQueue.Appointment.Api.Services.Dashboard;

public sealed class OperationalSummaryService(MediQueueDbContext db, TimeProvider clock)
{
    public async Task<OperationalSummary?> GetAsync(Guid userId, string role, DateOnly? selectedDate, CancellationToken ct)
    {
        if (!SystemRoles.All.Contains(role, StringComparer.Ordinal) ||
            !await db.Users.AsNoTracking().AnyAsync(u => u.Id == userId && u.IsActive, ct)) return null;
        Guid? doctorId = null;
        if (role == SystemRoles.Doctor)
        {
            doctorId = await db.Doctors.AsNoTracking().Where(d => d.UserId == userId && d.IsActive)
                .Select(d => (Guid?)d.Id).SingleOrDefaultAsync(ct);
            if (doctorId is null) return null;
        }
        if (role == SystemRoles.Patient &&
            !await db.Patients.AsNoTracking().AnyAsync(p => p.UserId == userId && p.IsActive, ct)) return null;

        DateTimeOffset now = clock.GetUtcNow();
        DateOnly date = selectedDate ?? BusinessTime.GetVietnamServiceDate(now);
        if (date == DateOnly.MaxValue) return null;
        DateTimeOffset from = BusinessTime.ToUtc(date, TimeOnly.MinValue);
        DateTimeOffset until = BusinessTime.ToUtc(date.AddDays(1), TimeOnly.MinValue);
        var appointments = db.Appointments.AsNoTracking();
        if (role == SystemRoles.Patient) appointments = appointments.Where(a => a.Patient.UserId == userId && a.Patient.IsActive);
        if (doctorId is Guid ownDoctor) appointments = appointments.Where(a => a.TimeSlot.DoctorId == ownDoctor);

        var today = await appointments.Where(a => a.TimeSlot.StartAtUtc >= from && a.TimeSlot.StartAtUtc < until)
            .GroupBy(a => 1).Select(g => new
            {
                Total = g.Count(),
                Pending = g.Count(a => a.Status == AppointmentStatus.PendingNumber),
                Waiting = g.Count(a => a.Status == AppointmentStatus.Waiting),
                CheckedInWaiting = g.Count(a => a.Status == AppointmentStatus.Waiting && a.CheckedInAtUtc != null),
                Serving = g.Count(a => a.Status == AppointmentStatus.Serving),
                Completed = g.Count(a => a.Status == AppointmentStatus.Completed),
                Cancelled = g.Count(a => a.Status == AppointmentStatus.Cancelled),
                NoShow = g.Count(a => a.Status == AppointmentStatus.NoShow),
                NeedsCheckIn = g.Count(a => a.Status == AppointmentStatus.Waiting &&
                    a.CheckedInAtUtc == null && a.QueueTicket != null &&
                    a.QueueTicket.Status == QueueTicketStatus.Waiting)
            }).SingleOrDefaultAsync(ct);

        int appointmentBadge;
        int queueBadge = 0;
        DateTimeOffset? nextExpiry = null;
        if (role == SystemRoles.Patient)
        {
            appointmentBadge = await appointments.CountAsync(a => a.Status == AppointmentStatus.Serving ||
                a.Status == AppointmentStatus.Waiting && a.CheckedInAtUtc != null ||
                (a.Status == AppointmentStatus.PendingNumber || a.Status == AppointmentStatus.Waiting) &&
                a.TimeSlot.EndAtUtc > now, ct);
            nextExpiry = await appointments.Where(a => a.CheckedInAtUtc == null &&
                (a.Status == AppointmentStatus.PendingNumber || a.Status == AppointmentStatus.Waiting) &&
                a.TimeSlot.EndAtUtc > now).MinAsync(a => (DateTimeOffset?)a.TimeSlot.EndAtUtc, ct);
        }
        else if (role == SystemRoles.Receptionist)
        {
            appointmentBadge = today?.NeedsCheckIn ?? 0;
            queueBadge = await db.QueueTickets.AsNoTracking().CountAsync(t => t.ServiceDate == date &&
                t.Status == QueueTicketStatus.Waiting && t.Appointment.CheckedInAtUtc != null, ct);
        }
        else if (role == SystemRoles.Doctor)
        {
            appointmentBadge = (today?.Pending ?? 0) + (today?.Waiting ?? 0) + (today?.Serving ?? 0);
            queueBadge = await db.QueueTickets.AsNoTracking().CountAsync(t => t.DoctorId == doctorId &&
                t.ServiceDate == date && t.Status == QueueTicketStatus.Waiting &&
                t.Appointment.CheckedInAtUtc != null && t.Appointment.TimeSlot.StartAtUtc <= now, ct);
            nextExpiry = await db.QueueTickets.AsNoTracking().Where(t => t.DoctorId == doctorId &&
                t.ServiceDate == date && t.Status == QueueTicketStatus.Waiting &&
                t.Appointment.CheckedInAtUtc != null && t.Appointment.TimeSlot.StartAtUtc > now)
                .MinAsync(t => (DateTimeOffset?)t.Appointment.TimeSlot.StartAtUtc, ct);
        }
        else
        {
            appointmentBadge = (today?.Pending ?? 0) + (today?.Waiting ?? 0) + (today?.Serving ?? 0);
            queueBadge = await db.QueueTickets.AsNoTracking().CountAsync(t => t.ServiceDate == date &&
                (t.Status == QueueTicketStatus.Waiting || t.Status == QueueTicketStatus.Serving), ct);
        }
        if (selectedDate is null)
        {
            DateTimeOffset midnight = BusinessTime.ToUtc(date.AddDays(1), TimeOnly.MinValue);
            if (nextExpiry is null || nextExpiry > midnight) nextExpiry = midnight;
        }
        return new(role, date, now, appointmentBadge, queueBadge, nextExpiry,
            today?.Total ?? 0, today?.Pending ?? 0, today?.Waiting ?? 0,
            today?.CheckedInWaiting ?? 0, today?.Serving ?? 0, today?.Completed ?? 0,
            today?.Cancelled ?? 0, today?.NoShow ?? 0, today?.NeedsCheckIn ?? 0, doctorId);
    }

    public async Task<DoctorDailyActivityPage?> DoctorsAsync(Guid userId, string role,
        DateOnly date, int page, CancellationToken ct)
    {
        if (role is not (SystemRoles.Admin or SystemRoles.Receptionist) ||
            page is < 1 or > 10000 || date == DateOnly.MaxValue ||
            !await db.Users.AsNoTracking().AnyAsync(u => u.Id == userId && u.IsActive, ct)) return null;
        DateTimeOffset from = BusinessTime.ToUtc(date, TimeOnly.MinValue);
        DateTimeOffset until = BusinessTime.ToUtc(date.AddDays(1), TimeOnly.MinValue);
        var groups = db.Appointments.AsNoTracking()
            .Where(a => a.TimeSlot.StartAtUtc >= from && a.TimeSlot.StartAtUtc < until)
            .GroupBy(a => new
            {
                a.TimeSlot.DoctorId,
                a.TimeSlot.Doctor.DisplayName,
                DepartmentName = a.TimeSlot.Doctor.Department.Name
            });
        int total = await groups.CountAsync(ct);
        const int pageSize = 12;
        var rows = await groups.OrderBy(g => g.Key.DisplayName).ThenBy(g => g.Key.DoctorId)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(g => new DoctorDailyActivity(
                g.Key.DoctorId, g.Key.DisplayName, g.Key.DepartmentName,
                g.Where(a => a.QueueTicket != null && a.QueueTicket.Status == QueueTicketStatus.Serving)
                    .Select(a => a.TimeSlot.Room.Name).FirstOrDefault(),
                g.Where(a => a.QueueTicket != null && a.QueueTicket.Status == QueueTicketStatus.Serving)
                    .Select(a => (int?)a.QueueTicket!.QueueNumber).FirstOrDefault(),
                g.Count(),
                g.Count(a => a.Status == AppointmentStatus.Waiting),
                g.Count(a => a.Status == AppointmentStatus.Serving),
                g.Count(a => a.Status == AppointmentStatus.Completed),
                g.Count(a => a.Status == AppointmentStatus.NoShow),
                g.Count(a => a.QueueTicket != null && a.QueueTicket.Status == QueueTicketStatus.Waiting),
                g.Count(a => a.QueueTicket != null && a.QueueTicket.Status == QueueTicketStatus.Waiting &&
                    a.CheckedInAtUtc != null),
                g.Count(a => a.QueueTicket != null && a.QueueTicket.Status == QueueTicketStatus.Completed)))
            .ToListAsync(ct);
        return new(rows, total, page, pageSize, date);
    }
}
