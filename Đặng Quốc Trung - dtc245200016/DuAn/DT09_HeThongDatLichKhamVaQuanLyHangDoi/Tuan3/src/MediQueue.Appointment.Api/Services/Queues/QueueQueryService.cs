using System.Data;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using MediQueue.Appointment.Api.Services;
using MediQueue.Contracts.Queues;
using MediQueue.Domain.Appointments;
using MediQueue.Domain.Queues;
using MediQueue.Domain.Security;
using MediQueue.Domain.Time;
using MediQueue.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MediQueue.Appointment.Api.Services.Queues;

public sealed class QueueQueryService(MediQueueDbContext db, TimeProvider clock) : IQueueQueryService
{
    public async Task<AccountServiceResult<IReadOnlyList<QueueDoctorOptionDto>>> GetDoctorsAsync(
        ClaimsPrincipal user, CancellationToken ct)
    {
        if (!Guid.TryParse(user.FindFirstValue(JwtRegisteredClaimNames.Sub), out Guid userId) ||
            !await db.Users.AsNoTracking().AnyAsync(u => u.Id == userId && u.IsActive, ct))
            return AccountServiceResult<IReadOnlyList<QueueDoctorOptionDto>>.Failure(
                new(401, "Phiên không hợp lệ", "Vui lòng đăng nhập lại.", Code: "invalid-session"));
        if (!user.IsInRole(SystemRoles.Doctor) && !user.IsInRole(SystemRoles.Admin) &&
            !user.IsInRole(SystemRoles.Receptionist))
            return AccountServiceResult<IReadOnlyList<QueueDoctorOptionDto>>.Failure(
                new(403, "Không có quyền", "Tài khoản không được phép tra cứu danh sách bác sĩ.", Code: "role-forbidden"));
        bool ownOnly = user.IsInRole(SystemRoles.Doctor);
        var doctors = await db.Doctors.AsNoTracking()
            .Where(d => d.IsActive && (!ownOnly || d.UserId == userId))
            .OrderBy(d => d.DisplayName).ThenBy(d => d.Id)
            .Select(d => new QueueDoctorOptionDto(d.Id, d.DisplayName, d.Department.Name))
            .ToListAsync(ct);
        return AccountServiceResult<IReadOnlyList<QueueDoctorOptionDto>>.Success(doctors);
    }

    public async Task<AccountServiceResult<QueueSummaryDto>> GetAsync(ClaimsPrincipal user, Guid doctorId,
        DateOnly? date, Guid? appointmentId, CancellationToken ct)
    {
        if (doctorId == Guid.Empty || appointmentId == Guid.Empty || date == DateOnly.MinValue || date == DateOnly.MaxValue)
            return Fail(400, "Tham số không hợp lệ", "Bác sĩ, ngày khám hoặc mã lịch hẹn không hợp lệ.", "invalid-queue-query");
        if (!Guid.TryParse(user.FindFirstValue(JwtRegisteredClaimNames.Sub), out Guid userId) ||
            !await db.Users.AsNoTracking().AnyAsync(u => u.Id == userId && u.IsActive, ct))
            return Fail(401, "Phiên không hợp lệ", "Vui lòng đăng nhập lại.", "invalid-session");
        string? role = SystemRoles.All.FirstOrDefault(user.IsInRole);
        if (role is null) return Fail(403, "Không có quyền", "Tài khoản không được phép tra cứu hàng đợi.", "role-forbidden");
        if (role == SystemRoles.Doctor && !await db.Doctors.AsNoTracking()
                .AnyAsync(d => d.Id == doctorId && d.UserId == userId && d.IsActive, ct))
            return Fail(403, "Không có quyền", "Bạn chỉ có thể xem hàng đợi của mình.", "doctor-scope-forbidden");
        if (role == SystemRoles.Patient && !await db.Patients.AsNoTracking()
                .AnyAsync(p => p.UserId == userId && p.IsActive, ct))
            return Fail(403, "Hồ sơ không khả dụng", "Vui lòng liên hệ bộ phận tiếp nhận.", "patient-unavailable");
        if (appointmentId.HasValue && role != SystemRoles.Patient)
            return Fail(400, "Tham số không hợp lệ", "Mã lịch hẹn chỉ dùng cho lượt khám của bệnh nhân.", "invalid-queue-query");

        DateTimeOffset now = clock.GetUtcNow();
        DateOnly serviceDate = date ?? BusinessTime.GetVietnamServiceDate(now);
        DateTimeOffset from = BusinessTime.ToUtc(serviceDate, TimeOnly.MinValue);
        DateTimeOffset until = BusinessTime.ToUtc(serviceDate.AddDays(1), TimeOnly.MinValue);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var doctor = await db.Doctors.AsNoTracking().Where(d => d.Id == doctorId)
            .Select(d => new { d.Id, d.DisplayName, Department = d.Department.Name })
            .SingleOrDefaultAsync(ct);
        if (doctor is null) return Fail(404, "Không tìm thấy bác sĩ", "Bác sĩ không tồn tại.", "doctor-not-found");
        var queue = await db.DailyQueues.AsNoTracking()
            .Where(q => q.DoctorId == doctorId && q.ServiceDate == serviceDate)
            .Select(q => new { q.Id, q.LastIssuedNumber, q.Version }).SingleOrDefaultAsync(ct);
        bool includePatientName = role is SystemRoles.Doctor or SystemRoles.Receptionist;
        List<TicketRow> tickets = queue is null ? [] : await db.QueueTickets.AsNoTracking()
            .Where(t => t.DailyQueueId == queue.Id)
            .OrderBy(t => t.Appointment.TimeSlot.StartAtUtc).ThenBy(t => t.QueueNumber)
            .Select(t => new TicketRow(t.Id, t.AppointmentId,
                t.QueueNumber, t.Status, t.Appointment.TimeSlot.StartAtUtc,
                t.Appointment.TimeSlot.Room.Name,
                includePatientName ? t.Appointment.Patient.FullName : null,
                t.Appointment.CheckedInAtUtc, t.ServingAtUtc)).ToListAsync(ct);
        List<VisitRow> visits = role == SystemRoles.Patient ? await db.Appointments.AsNoTracking()
            .Where(a => a.Patient.UserId == userId && a.TimeSlot.DoctorId == doctorId &&
                a.TimeSlot.StartAtUtc >= from && a.TimeSlot.StartAtUtc < until &&
                (!appointmentId.HasValue || a.Id == appointmentId.Value))
            .OrderBy(a => a.TimeSlot.StartAtUtc).ThenBy(a => a.Id)
            .Select(a => new VisitRow(a.Id, a.TimeSlotId, a.Status,
                a.TimeSlot.StartAtUtc, a.TimeSlot.Room.Name, a.CheckedInAtUtc)).ToListAsync(ct) : [];
        if (appointmentId.HasValue && visits.Count == 0)
            return Fail(404, "Không tìm thấy lượt khám", "Lượt khám không tồn tại hoặc không thuộc tài khoản của bạn.", "visit-not-found");

        var ordering = tickets.Select(t => (t.QueueNumber, t.StartAtUtc, t.Status)).ToArray();
        var ticketByAppointment = tickets.ToDictionary(t => t.AppointmentId);
        var myVisits = visits.Select(v =>
        {
            ticketByAppointment.TryGetValue(v.AppointmentId, out TicketRow? own);
            int? ahead = own is not null && own.Status == QueueTicketStatus.Waiting
                ? QueueQueryRules.CountPeopleAhead(ordering, own.QueueNumber, own.StartAtUtc) : null;
            return new QueueVisitDto(v.AppointmentId, v.TimeSlotId, v.Status.ToString(),
                own?.QueueNumber, ahead, v.RoomName, v.StartAtUtc, v.CheckedInAtUtc);
        }).ToArray();
        bool isToday = serviceDate == BusinessTime.GetVietnamServiceDate(now);
        bool serving = tickets.Any(t => t.Status == QueueTicketStatus.Serving);
        TicketRow? firstWaitingReady = tickets.FirstOrDefault(t =>
            t.Status == QueueTicketStatus.Waiting && t.StartAtUtc <= now);
        var publicTickets = role == SystemRoles.Patient ? [] : tickets.Select(t =>
            new QueueTicketDto(t.QueueNumber, t.Status.ToString(), t.RoomName, t.StartAtUtc,
                t.Id, t.AppointmentId, t.PatientName,
                t.CheckedInAtUtc, t.ServingAtUtc,
                role == SystemRoles.Receptionist && isToday && t.Status == QueueTicketStatus.Waiting &&
                    t.CheckedInAtUtc is null,
                role == SystemRoles.Doctor && isToday && !serving && firstWaitingReady?.Id == t.Id &&
                    t.CheckedInAtUtc is null)).ToArray();
        var result = new QueueSummaryDto(doctorId, doctor.DisplayName, doctor.Department, serviceDate,
            queue?.LastIssuedNumber ?? 0,
            tickets.Where(t => t.Status == QueueTicketStatus.Serving).Select(t => (int?)t.QueueNumber).FirstOrDefault(),
            tickets.Count(t => t.Status == QueueTicketStatus.Waiting),
            tickets.Count(t => t.Status == QueueTicketStatus.Serving),
            tickets.Count(t => t.Status == QueueTicketStatus.Completed),
            tickets.Count(t => t.Status == QueueTicketStatus.Cancelled),
            tickets.Count(t => t.Status == QueueTicketStatus.NoShow),
            queue?.Version ?? 0, clock.GetUtcNow(), myVisits, publicTickets,
            tickets.Count(t => t.Status == QueueTicketStatus.Waiting && t.CheckedInAtUtc.HasValue),
            role == SystemRoles.Doctor && isToday && !serving && tickets.Any(t =>
                t.Status == QueueTicketStatus.Waiting && t.CheckedInAtUtc.HasValue &&
                t.StartAtUtc <= now));
        await transaction.CommitAsync(ct);
        return AccountServiceResult<QueueSummaryDto>.Success(result);
    }

    private static AccountServiceResult<QueueSummaryDto> Fail(int status, string title, string detail, string code) =>
        AccountServiceResult<QueueSummaryDto>.Failure(new(status, title, detail, Code: code));

    private sealed record TicketRow(Guid Id, Guid AppointmentId, int QueueNumber,
        QueueTicketStatus Status, DateTimeOffset StartAtUtc, string RoomName,
        string? PatientName, DateTimeOffset? CheckedInAtUtc, DateTimeOffset? ServingAtUtc);
    private sealed record VisitRow(Guid AppointmentId, Guid TimeSlotId, AppointmentStatus Status,
        DateTimeOffset StartAtUtc, string RoomName, DateTimeOffset? CheckedInAtUtc);
}
