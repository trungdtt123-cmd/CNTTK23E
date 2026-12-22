using System.Data;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text.Json;
using MediQueue.Appointment.Api.Services;
using MediQueue.Contracts.Appointments;
using MediQueue.Domain.Appointments;
using MediQueue.Domain.Common;
using MediQueue.Domain.Queues;
using MediQueue.Domain.Security;
using MediQueue.Domain.Time;
using MediQueue.Infrastructure.Persistence;
using MediQueue.Infrastructure.Persistence.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using BookingEntity = MediQueue.Domain.Appointments.Appointment;

namespace MediQueue.Appointment.Api.Services.Appointments;

public sealed class AppointmentManagementService(MediQueueDbContext db, TimeProvider clock) : IAppointmentManagementService
{
    public async Task<AccountServiceResult<AppointmentPage>> ListAsync(ClaimsPrincipal user, AppointmentQuery query, CancellationToken ct)
    {
        var scope = await ScopeAsync(user, ct);
        if (!scope.Succeeded) return Fail<AppointmentPage>(scope.Error!);
        if (query.Page < 1 || query.PageSize is < 1 or > 50 ||
            (query.From.HasValue && query.To.HasValue && (query.To.Value.DayNumber < query.From.Value.DayNumber ||
             query.To.Value.DayNumber - query.From.Value.DayNumber > 366)) ||
            (query.Search?.Length > 100) || query.To == DateOnly.MaxValue)
            return Fail<AppointmentPage>(400, "Bộ lọc không hợp lệ", "Trang, khoảng ngày hoặc từ khóa không hợp lệ.", "invalid-query");
        if (!string.IsNullOrWhiteSpace(query.Status) &&
            (!Enum.TryParse<AppointmentStatus>(query.Status, true, out var parsedStatus) || !Enum.IsDefined(parsedStatus)))
            return Fail<AppointmentPage>(400, "Trạng thái không hợp lệ", "Vui lòng chọn trạng thái lịch hẹn hợp lệ.", "invalid-status");
        if (query.Timeline is not null and not "upcoming" and not "history" and not "attention" and not "checkin" and not "closed")
            return Fail<AppointmentPage>(400, "Bộ lọc không hợp lệ", "Vui lòng chọn nhóm lịch khám hợp lệ.", "invalid-timeline");
        if (query.Timeline == "attention" && scope.Value!.Role != SystemRoles.Patient ||
            query.Timeline == "checkin" && scope.Value!.Role != SystemRoles.Receptionist ||
            query.Timeline == "closed" && scope.Value!.Role is not (SystemRoles.Admin or SystemRoles.Receptionist))
            return Fail<AppointmentPage>(403, "Không có quyền", "Nhóm lịch không thuộc phạm vi truy cập.", "timeline-forbidden");
        IQueryable<BookingEntity> appointments = Authorized(scope.Value!).AsNoTracking();
        DateTimeOffset now = clock.GetUtcNow();
        if (query.Timeline == "upcoming")
            appointments = appointments.Where(a => a.TimeSlot.StartAtUtc >= now &&
                (a.Status == AppointmentStatus.PendingNumber || a.Status == AppointmentStatus.Waiting || a.Status == AppointmentStatus.Serving));
        if (query.Timeline == "history")
            appointments = appointments.Where(a => a.TimeSlot.StartAtUtc < now ||
                a.Status == AppointmentStatus.Completed || a.Status == AppointmentStatus.Cancelled || a.Status == AppointmentStatus.NoShow);
        if (query.Timeline == "attention")
            appointments = appointments.Where(a => a.Status == AppointmentStatus.Serving ||
                (a.Status == AppointmentStatus.Waiting && a.CheckedInAtUtc != null) ||
                (a.TimeSlot.EndAtUtc > now &&
                    (a.Status == AppointmentStatus.PendingNumber || a.Status == AppointmentStatus.Waiting)));
        if (query.Timeline == "checkin")
        {
            DateOnly targetDate = query.From ?? BusinessTime.GetVietnamServiceDate(now);
            if (targetDate == DateOnly.MaxValue || query.To.HasValue && query.To != targetDate)
                return Fail<AppointmentPage>(400, "Ngày khám không hợp lệ", "Chỉ chọn một ngày cho danh sách tiếp nhận.", "invalid-date");
            DateTimeOffset fromToday = BusinessTime.ToUtc(targetDate, TimeOnly.MinValue);
            DateTimeOffset untilToday = BusinessTime.ToUtc(targetDate.AddDays(1), TimeOnly.MinValue);
            appointments = appointments.Where(a => a.TimeSlot.StartAtUtc >= fromToday &&
                a.TimeSlot.StartAtUtc < untilToday && a.Status == AppointmentStatus.Waiting &&
                a.CheckedInAtUtc == null && a.QueueTicket != null &&
                a.QueueTicket.Status == QueueTicketStatus.Waiting);
        }
        if (query.Timeline == "closed")
            appointments = appointments.Where(a => a.Status == AppointmentStatus.Cancelled ||
                a.Status == AppointmentStatus.NoShow);
        if (query.From.HasValue)
        {
            DateTimeOffset from = BusinessTime.ToUtc(query.From.Value, TimeOnly.MinValue);
            appointments = appointments.Where(a => a.TimeSlot.StartAtUtc >= from);
        }
        if (query.To.HasValue)
        {
            DateTimeOffset until = BusinessTime.ToUtc(query.To.Value.AddDays(1), TimeOnly.MinValue);
            appointments = appointments.Where(a => a.TimeSlot.StartAtUtc < until);
        }
        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            var status = Enum.Parse<AppointmentStatus>(query.Status, true);
            appointments = appointments.Where(a => a.Status == status);
        }
        if (query.DoctorId.HasValue) appointments = appointments.Where(a => a.TimeSlot.DoctorId == query.DoctorId);
        if (query.DepartmentId.HasValue) appointments = appointments.Where(a => a.TimeSlot.Doctor.DepartmentId == query.DepartmentId);
        if (query.RoomId.HasValue) appointments = appointments.Where(a => a.TimeSlot.RoomId == query.RoomId);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            string keyword = query.Search.Trim();
            if (Guid.TryParse(keyword, out Guid id)) appointments = appointments.Where(a => a.Id == id);
            else if (scope.Value!.Role is SystemRoles.Admin or SystemRoles.Receptionist)
                appointments = appointments.Where(a => a.Patient.FullName.Contains(keyword));
            else appointments = appointments.Where(a => a.TimeSlot.Doctor.DisplayName.Contains(keyword));
        }
        int count = await appointments.CountAsync(ct);
        if ((long)(query.Page - 1) * query.PageSize >= int.MaxValue)
            return Fail<AppointmentPage>(400, "Trang không hợp lệ", "Số trang vượt giới hạn.", "invalid-page");
        IQueryable<BookingEntity> ordered = query.Timeline == "attention"
            ? appointments.OrderBy(a => a.Status == AppointmentStatus.Serving ? 0 :
                a.Status == AppointmentStatus.Waiting && a.CheckedInAtUtc != null ? 1 : 2)
                .ThenBy(a => a.TimeSlot.StartAtUtc).ThenBy(a => a.Id)
            : query.Timeline is "upcoming" or "checkin"
            ? appointments.OrderBy(a => a.TimeSlot.StartAtUtc).ThenBy(a => a.Id)
            : appointments.OrderByDescending(a => a.TimeSlot.StartAtUtc).ThenBy(a => a.Id);
        var rows = await ordered
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .Select(a => new
            {
                a.Id,
                a.TimeSlotId,
                a.Status,
                a.CreatedAtUtc,
                a.CancelledAtUtc,
                a.CheckedInAtUtc,
                a.TimeSlot.StartAtUtc,
                a.TimeSlot.EndAtUtc,
                a.TimeSlot.DoctorId,
                DoctorName = a.TimeSlot.Doctor.DisplayName,
                DepartmentName = a.TimeSlot.Doctor.Department.Name,
                RoomName = a.TimeSlot.Room.Name,
                RoomLocation = a.TimeSlot.Room.Location,
                PatientName = a.Patient.FullName,
                QueueNumber = a.QueueTicket != null ? (int?)a.QueueTicket.QueueNumber : null
            }).ToListAsync(ct);
        var items = rows.Select(a => Build(a.Id, a.TimeSlotId, a.Status, a.CreatedAtUtc, a.CancelledAtUtc,
            a.CheckedInAtUtc, a.StartAtUtc, a.EndAtUtc, a.DoctorId, a.DoctorName, a.DepartmentName,
            a.RoomName, a.RoomLocation, a.PatientName, a.QueueNumber, scope.Value!.Role, now)).ToList();
        return AccountServiceResult<AppointmentPage>.Success(new(items, count, query.Page, query.PageSize));
    }

    public async Task<AccountServiceResult<AppointmentBookingResponse>> GetAsync(ClaimsPrincipal user, Guid id, CancellationToken ct)
    {
        var scope = await ScopeAsync(user, ct);
        if (!scope.Succeeded) return Fail<AppointmentBookingResponse>(scope.Error!);
        BookingEntity? a = await Authorized(scope.Value!).AsNoTracking()
            .Include(a => a.Patient).Include(a => a.QueueTicket)
            .Include(a => a.TimeSlot).ThenInclude(s => s.Doctor).ThenInclude(d => d.Department)
            .Include(a => a.TimeSlot).ThenInclude(s => s.Room)
            .SingleOrDefaultAsync(a => a.Id == id, ct);
        if (a is null) return Fail<AppointmentBookingResponse>(404, "Không tìm thấy lịch hẹn", "Lịch hẹn không tồn tại hoặc ngoài phạm vi truy cập.", "appointment-not-found");
        return AccountServiceResult<AppointmentBookingResponse>.Success(Build(a.Id, a.TimeSlotId, a.Status,
            a.CreatedAtUtc, a.CancelledAtUtc, a.CheckedInAtUtc, a.TimeSlot.StartAtUtc, a.TimeSlot.EndAtUtc,
            a.TimeSlot.DoctorId, a.TimeSlot.Doctor.DisplayName, a.TimeSlot.Doctor.Department.Name,
            a.TimeSlot.Room.Name, a.TimeSlot.Room.Location, a.Patient.FullName, a.QueueTicket?.QueueNumber,
            scope.Value!.Role, clock.GetUtcNow()));
    }

    public async Task<AccountServiceResult<AppointmentCancelled>> CancelAsync(ClaimsPrincipal user, Guid id, CancellationToken ct)
    {
        var scope = await ScopeAsync(user, ct);
        if (!scope.Succeeded) return Fail<AppointmentCancelled>(scope.Error!);
        if (scope.Value!.Role is not SystemRoles.Patient and not SystemRoles.Receptionist)
            return Fail<AppointmentCancelled>(403, "Không có quyền", "Tài khoản không có quyền hủy lịch khám.", "cancellation-forbidden");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            BookingEntity? a = await Authorized(scope.Value).Include(a => a.TimeSlot)
                .Include(a => a.QueueTicket).ThenInclude(t => t!.DailyQueue)
                .SingleOrDefaultAsync(a => a.Id == id, ct);
            if (a is null) return Fail<AppointmentCancelled>(404, "Không tìm thấy lịch hẹn", "Lịch hẹn không tồn tại hoặc ngoài phạm vi truy cập.", "appointment-not-found");
            if (a.Status == AppointmentStatus.Cancelled)
                return AccountServiceResult<AppointmentCancelled>.Success(new(id, true));
            DateTimeOffset now = clock.GetUtcNow();
            if (a.Status is not AppointmentStatus.PendingNumber and not AppointmentStatus.Waiting ||
                now >= a.TimeSlot.StartAtUtc || a.CheckedInAtUtc.HasValue)
                return Fail<AppointmentCancelled>(409, "Không thể hủy lịch", "Lịch đã bắt đầu, đã tiếp nhận hoặc không còn ở trạng thái cho phép hủy.", "cancellation-not-allowed");
            string previousStatus = a.Status.ToString();
            a.Cancel(now, a.TimeSlot.StartAtUtc);
            a.TimeSlot.ReleasePlace();
            if (a.QueueTicket is not null)
            {
                if (a.QueueTicket.Status != QueueTicketStatus.Waiting)
                    return Fail<AppointmentCancelled>(409, "Hàng đợi đã thay đổi", "Vui lòng tải lại lịch khám.", "queue-state-conflict");
                a.QueueTicket.Cancel(now);
                a.QueueTicket.DailyQueue.IncrementVersion();
                db.QueueTransitions.Add(new QueueTransition(Guid.NewGuid(), a.QueueTicket.Id,
                    QueueTicketStatus.Waiting, QueueTicketStatus.Cancelled, scope.Value.UserId, now));
                Guid queueMessageId = Guid.NewGuid();
                db.OutboxMessages.Add(new OutboxMessage(queueMessageId, "QueueChanged",
                    JsonSerializer.Serialize(new QueueChangedEvent(queueMessageId, a.Id, a.TimeSlot.DoctorId,
                        BusinessTime.GetVietnamServiceDate(a.TimeSlot.StartAtUtc), a.QueueTicket.QueueNumber,
                        a.QueueTicket.DailyQueue.Version, now, a.Id)), now, a.Id));
            }
            Guid eventId = Guid.NewGuid();
            db.OutboxMessages.Add(new OutboxMessage(eventId, "AppointmentCancelled",
                JsonSerializer.Serialize(new AppointmentCancelledEvent(eventId, a.Id, a.TimeSlot.DoctorId,
                    BusinessTime.GetVietnamServiceDate(a.TimeSlot.StartAtUtc), now, a.Id)), now, a.Id));
            db.AuditLogs.Add(new AuditLog(Guid.NewGuid(), scope.Value.UserId, "AppointmentCancelled",
                "Appointment", a.Id.ToString("D"), now,
                JsonSerializer.Serialize(new { FromStatus = previousStatus, ToStatus = nameof(AppointmentStatus.Cancelled) })));
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return AccountServiceResult<AppointmentCancelled>.Success(new(id, false));
        }
        catch (DomainRuleException) { return Fail<AppointmentCancelled>(409, "Dữ liệu lịch không nhất quán", "Vui lòng tải lại lịch và liên hệ bộ phận tiếp nhận nếu lỗi tiếp diễn.", "cancellation-conflict"); }
        catch (DbUpdateConcurrencyException) { return Conflict(); }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException sql && sql.Number is 2601 or 2627 or 547 or 1205 or 3960 or 1222) { return Conflict(); }
        catch (SqlException ex) when (ex.Number is 1205 or 3960 or 1222) { return Conflict(); }
    }

    private IQueryable<BookingEntity> Authorized(ActorScope scope)
    {
        IQueryable<BookingEntity> q = db.Appointments;
        if (scope.Role == SystemRoles.Patient) q = q.Where(a => a.Patient.UserId == scope.UserId && a.Patient.IsActive);
        if (scope.Role == SystemRoles.Doctor) q = q.Where(a => a.TimeSlot.Doctor.UserId == scope.UserId);
        return q;
    }

    private async Task<AccountServiceResult<ActorScope>> ScopeAsync(ClaimsPrincipal user, CancellationToken ct)
    {
        if (!Guid.TryParse(user.FindFirstValue(JwtRegisteredClaimNames.Sub), out Guid userId) ||
            !await db.Users.AnyAsync(u => u.Id == userId && u.IsActive, ct))
            return Fail<ActorScope>(401, "Phiên đăng nhập không hợp lệ", "Vui lòng đăng nhập lại.", "invalid-session");
        string? role = SystemRoles.All.FirstOrDefault(user.IsInRole);
        if (role is null) return Fail<ActorScope>(403, "Không có quyền", "Tài khoản không được phép xem lịch khám.", "role-forbidden");
        if (role == SystemRoles.Patient && !await db.Patients.AnyAsync(p => p.UserId == userId && p.IsActive, ct))
            return Fail<ActorScope>(403, "Hồ sơ không khả dụng", "Vui lòng liên hệ bộ phận tiếp nhận.", "patient-unavailable");
        if (role == SystemRoles.Doctor && !await db.Doctors.AnyAsync(d => d.UserId == userId && d.IsActive, ct))
            return Fail<ActorScope>(403, "Hồ sơ không khả dụng", "Vui lòng liên hệ quản trị viên.", "doctor-unavailable");
        return AccountServiceResult<ActorScope>.Success(new(userId, role));
    }

    private static AppointmentBookingResponse Build(Guid id, Guid slotId, AppointmentStatus status,
        DateTimeOffset created, DateTimeOffset? cancelled, DateTimeOffset? checkedIn,
        DateTimeOffset startUtc, DateTimeOffset endUtc, Guid doctorId, string doctor,
        string department, string room, string? location, string patient, int? number,
        string role, DateTimeOffset now)
    {
        var (date, start) = BusinessTime.ToVietnam(startUtc);
        var (_, end) = BusinessTime.ToVietnam(endUtc);
        bool canCancel = (role is SystemRoles.Patient or SystemRoles.Receptionist) &&
            (status is AppointmentStatus.PendingNumber or AppointmentStatus.Waiting) &&
            checkedIn is null && now < startUtc;
        return new(id, doctorId, doctor, department, room, slotId, date, start, end,
            status.ToString(), number, role == SystemRoles.Patient ? null : patient,
            location, created, cancelled, canCancel, checkedIn);
    }

    private sealed record ActorScope(Guid UserId, string Role);
    private static AccountServiceResult<T> Fail<T>(int code, string title, string detail, string key) =>
        AccountServiceResult<T>.Failure(new(code, title, detail, Code: key));
    private static AccountServiceResult<T> Fail<T>(AccountServiceError error) => AccountServiceResult<T>.Failure(error);
    private static AccountServiceResult<AppointmentCancelled> Conflict() =>
        Fail<AppointmentCancelled>(409, "Lịch khám vừa thay đổi", "Vui lòng tải lại lịch khám trước khi thử lại.", "cancellation-concurrency-conflict");
}
