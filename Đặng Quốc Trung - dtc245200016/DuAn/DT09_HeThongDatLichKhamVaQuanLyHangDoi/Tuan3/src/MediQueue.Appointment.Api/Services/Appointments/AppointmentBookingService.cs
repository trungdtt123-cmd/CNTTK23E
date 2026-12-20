using System.Data;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MediQueue.Contracts.Appointments;
using MediQueue.Domain.Appointments;
using MediQueue.Domain.Patients;
using MediQueue.Domain.Scheduling;
using MediQueue.Domain.Security;
using MediQueue.Domain.Time;
using MediQueue.Infrastructure.Persistence;
using MediQueue.Infrastructure.Persistence.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using BookingEntity = MediQueue.Domain.Appointments.Appointment;

namespace MediQueue.Appointment.Api.Services.Appointments;

public sealed class AppointmentBookingService(MediQueueDbContext db, TimeProvider clock) : IAppointmentBookingService
{
    public async Task<AccountServiceResult<AppointmentBookingPreview>> PreviewAsync(ClaimsPrincipal user, Guid slotId, CancellationToken ct)
    {
        Guid? userId = ActorId(user);
        if (userId is null) return Fail<AppointmentBookingPreview>(401, "Phiên đăng nhập không hợp lệ", "Vui lòng đăng nhập lại.", "invalid-session");
        if (!user.IsInRole(SystemRoles.Patient)) return Fail<AppointmentBookingPreview>(403, "Không có quyền", "Tài khoản không có quyền đặt lịch khám.", "patient-role-required");
        Patient? patient = await db.Patients.AsNoTracking().SingleOrDefaultAsync(p => p.UserId == userId && p.IsActive, ct);
        if (patient is null || !await db.Users.AnyAsync(u => u.Id == userId && u.IsActive, ct))
            return Fail<AppointmentBookingPreview>(403, "Hồ sơ chưa khả dụng", "Vui lòng liên hệ bộ phận tiếp nhận.", "patient-unavailable");
        TimeSlot? slot = await LoadSlot(slotId, ct);
        if (slot is null) return Fail<AppointmentBookingPreview>(404, "Không tìm thấy khung giờ", "Khung giờ khám không tồn tại.", "slot-not-found");
        string? issue = await SlotIssue(slot, ct);
        if (issue is not null) return Fail<AppointmentBookingPreview>(409, "Khung giờ không khả dụng", issue, "slot-unavailable");
        var (date, start) = BusinessTime.ToVietnam(slot.StartAtUtc);
        var (_, end) = BusinessTime.ToVietnam(slot.EndAtUtc);
        return AccountServiceResult<AppointmentBookingPreview>.Success(new(slot.Id, slot.DoctorId,
            slot.Doctor.DisplayName, slot.Doctor.Department.Name, slot.Room.Name, date, start, end,
            patient.FullName, patient.PhoneNumber, slot.RemainingCapacity));
    }

    public async Task<AccountServiceResult<AppointmentBookingResponse>> BookAsync(ClaimsPrincipal user, CreateAppointmentRequest request, Guid key, CancellationToken ct)
    {
        Guid? userId = ActorId(user);
        if (userId is null) return Fail<AppointmentBookingResponse>(401, "Phiên đăng nhập không hợp lệ", "Vui lòng đăng nhập lại.", "invalid-session");
        if (!user.IsInRole(SystemRoles.Patient)) return Fail<AppointmentBookingResponse>(403, "Không có quyền", "Tài khoản không có quyền đặt lịch khám.", "patient-role-required");
        if (key == Guid.Empty || request.TimeSlotId == Guid.Empty)
            return Fail<AppointmentBookingResponse>(400, "Dữ liệu không hợp lệ", "Cần khung giờ và mã xác nhận hợp lệ.", "invalid-booking-request");
        string fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"CreateAppointment:v1:{request.TimeSlotId:D}")));
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            Patient? patient = await db.Patients.SingleOrDefaultAsync(p => p.UserId == userId && p.IsActive, ct);
            if (patient is null || !await db.Users.AnyAsync(u => u.Id == userId && u.IsActive, ct))
                return Fail<AppointmentBookingResponse>(403, "Hồ sơ chưa khả dụng", "Vui lòng liên hệ bộ phận tiếp nhận.", "patient-unavailable");

            IdempotencyRequest? previous = await db.IdempotencyRequests.AsNoTracking()
                .SingleOrDefaultAsync(x => x.UserId == userId && x.IdempotencyKey == key, ct);
            if (previous is not null)
            {
                if (previous.RequestHash != fingerprint || previous.ResponseStatusCode != 201 || previous.ResourceId is null)
                    return Fail<AppointmentBookingResponse>(409, "Mã xác nhận đã được dùng", "Vui lòng bắt đầu một yêu cầu đặt lịch mới.", "idempotency-conflict");
                BookingEntity? existing = await db.Appointments.AsNoTracking()
                    .Include(a => a.TimeSlot).ThenInclude(s => s.Doctor).ThenInclude(d => d.Department)
                    .Include(a => a.TimeSlot).ThenInclude(s => s.Room)
                    .Include(a => a.QueueTicket)
                    .SingleOrDefaultAsync(a => a.Id == previous.ResourceId && a.PatientId == patient.Id, ct);
                return existing is null
                    ? Fail<AppointmentBookingResponse>(409, "Không thể xác minh lịch hẹn", "Vui lòng liên hệ bộ phận tiếp nhận.", "idempotency-resource-missing")
                    : AccountServiceResult<AppointmentBookingResponse>.Success(Project(existing));
            }

            TimeSlot? slot = await LoadSlot(request.TimeSlotId, ct);
            if (slot is null) return Fail<AppointmentBookingResponse>(404, "Không tìm thấy khung giờ", "Khung giờ khám không tồn tại.", "slot-not-found");
            string? issue = await SlotIssue(slot, ct);
            if (issue is not null) return Fail<AppointmentBookingResponse>(409, "Khung giờ không khả dụng", issue, "slot-unavailable");
            bool overlap = await db.Appointments.AsNoTracking().AnyAsync(a => a.PatientId == patient.Id &&
                (a.Status == AppointmentStatus.PendingNumber || a.Status == AppointmentStatus.Waiting || a.Status == AppointmentStatus.Serving) &&
                a.TimeSlot.StartAtUtc < slot.EndAtUtc && slot.StartAtUtc < a.TimeSlot.EndAtUtc, ct);
            if (overlap) return Fail<AppointmentBookingResponse>(409, "Trùng lịch khám", "Bạn đã có lịch khám trùng khoảng thời gian này.", "appointment-overlap");

            DateTimeOffset now = clock.GetUtcNow();
            if (slot.StartAtUtc <= now)
                return Fail<AppointmentBookingResponse>(409, "Khung giờ đã bắt đầu", "Không thể đặt lịch khi khung giờ đã bắt đầu.", "slot-started");
            slot.ReservePlace();
            BookingEntity appointment = new(Guid.NewGuid(), slot.Id, patient.Id, userId.Value, now);
            db.Appointments.Add(appointment);
            var (date, _) = BusinessTime.ToVietnam(slot.StartAtUtc);
            Guid messageId = Guid.NewGuid();
            var payload = new TicketIssuanceRequested(messageId, appointment.Id, slot.DoctorId, date, now, appointment.Id);
            db.OutboxMessages.Add(new OutboxMessage(messageId, nameof(TicketIssuanceRequested),
                JsonSerializer.Serialize(payload), now, appointment.Id));
            db.IdempotencyRequests.Add(new IdempotencyRequest(userId.Value, key, fingerprint, 201, appointment.Id, now));
            db.AuditLogs.Add(new AuditLog(Guid.NewGuid(), userId, "AppointmentBooked", "Appointment",
                appointment.Id.ToString("D"), now));
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return AccountServiceResult<AppointmentBookingResponse>.Success(Project(appointment, slot));
        }
        catch (DbUpdateConcurrencyException) { return Conflict(); }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException sql && sql.Number is 2601 or 2627 or 547 or 1205 or 3960 or 1222) { return Conflict(); }
        catch (SqlException ex) when (ex.Number is 1205 or 3960 or 1222) { return Conflict(); }
    }

    public async Task<AccountServiceResult<AppointmentBookingResponse>> GetAsync(ClaimsPrincipal user, Guid id, CancellationToken ct)
    {
        Guid? userId = ActorId(user);
        if (userId is null) return Fail<AppointmentBookingResponse>(401, "Phiên đăng nhập không hợp lệ", "Vui lòng đăng nhập lại.", "invalid-session");
        if (!user.IsInRole(SystemRoles.Patient)) return Fail<AppointmentBookingResponse>(403, "Không có quyền", "Tài khoản không có quyền xem lịch khám.", "patient-role-required");
        BookingEntity? appointment = await db.Appointments.AsNoTracking()
            .Include(a => a.TimeSlot).ThenInclude(s => s.Doctor).ThenInclude(d => d.Department)
            .Include(a => a.TimeSlot).ThenInclude(s => s.Room)
            .Include(a => a.QueueTicket)
            .SingleOrDefaultAsync(a => a.Id == id && a.Patient.UserId == userId && a.Patient.IsActive &&
                db.Users.Any(u => u.Id == userId && u.IsActive), ct);
        return appointment is null
            ? Fail<AppointmentBookingResponse>(404, "Không tìm thấy lịch hẹn", "Lịch hẹn không tồn tại hoặc không thuộc tài khoản của bạn.", "appointment-not-found")
            : AccountServiceResult<AppointmentBookingResponse>.Success(Project(appointment));
    }

    private Task<TimeSlot?> LoadSlot(Guid id, CancellationToken ct) => db.TimeSlots
        .Include(s => s.DoctorSchedule).Include(s => s.Doctor).ThenInclude(d => d.Department)
        .Include(s => s.Room).SingleOrDefaultAsync(s => s.Id == id, ct);

    private async Task<string?> SlotIssue(TimeSlot slot, CancellationToken ct)
    {
        if (!slot.IsActive) return "Khung giờ đã đóng.";
        if (slot.StartAtUtc <= clock.GetUtcNow()) return "Khung giờ đã bắt đầu.";
        if (slot.Capacity <= 0 || slot.BookedCount < 0 || slot.BookedCount >= slot.Capacity) return "Khung giờ đã hết chỗ.";
        var (date, start) = BusinessTime.ToVietnam(slot.StartAtUtc);
        var (endDate, end) = BusinessTime.ToVietnam(slot.EndAtUtc);
        DoctorSchedule schedule = slot.DoctorSchedule;
        if (!schedule.IsActive || endDate != date || !AppointmentBookingRules.IsScheduleMatch(slot, schedule, date, start, end))
            return "Lịch làm việc đã thay đổi.";
        if (!slot.Doctor.IsActive || !slot.Doctor.Department.IsActive || !slot.Room.IsActive ||
            !await db.Users.AnyAsync(u => u.Id == slot.Doctor.UserId && u.IsActive, ct))
            return "Bác sĩ, chuyên khoa hoặc phòng khám chưa khả dụng.";
        return null;
    }

    private static AppointmentBookingResponse Project(BookingEntity appointment) => Project(appointment, appointment.TimeSlot);
    private static AppointmentBookingResponse Project(BookingEntity appointment, TimeSlot slot)
    {
        var (date, start) = BusinessTime.ToVietnam(slot.StartAtUtc);
        var (_, end) = BusinessTime.ToVietnam(slot.EndAtUtc);
        return new(appointment.Id, slot.DoctorId, slot.Doctor.DisplayName, slot.Doctor.Department.Name,
            slot.Room.Name, slot.Id, date, start, end, appointment.Status.ToString(),
            appointment.QueueTicket?.QueueNumber);
    }
    private static Guid? ActorId(ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(JwtRegisteredClaimNames.Sub), out Guid id) ? id : null;
    private static AccountServiceResult<T> Fail<T>(int status, string title, string detail, string code) =>
        AccountServiceResult<T>.Failure(new(status, title, detail, Code: code));
    private static AccountServiceResult<AppointmentBookingResponse> Conflict() =>
        Fail<AppointmentBookingResponse>(409, "Lịch khám vừa thay đổi", "Vui lòng kiểm tra lại khung giờ và thử lại.", "booking-concurrency-conflict");
}
