using System.Data;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text.Json;
using MediQueue.Appointment.Api.Services;
using MediQueue.Contracts.Scheduling;
using MediQueue.Domain.Scheduling;
using MediQueue.Domain.Time;
using MediQueue.Infrastructure.Persistence;
using MediQueue.Infrastructure.Persistence.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace MediQueue.Appointment.Api.Services.Scheduling;

public sealed class TimeSlotService(MediQueueDbContext db, TimeProvider clock) : ITimeSlotService
{
    public Task<AccountServiceResult<PagedTimeSlots>> ListAsync(TimeSlotQuery query, CancellationToken ct) =>
        ListCoreAsync(query, null, ct);

    public async Task<AccountServiceResult<PagedTimeSlots>> MineAsync(ClaimsPrincipal user, TimeSlotQuery query, CancellationToken ct)
    {
        Guid? userId = ActorId(user);
        if (userId is null) return Fail<PagedTimeSlots>(401, "Chưa xác thực", "Phiên đăng nhập không hợp lệ.");
        Guid? doctorId = await db.Doctors.AsNoTracking().Where(x => x.UserId == userId)
            .Select(x => (Guid?)x.Id).SingleOrDefaultAsync(ct);
        return doctorId is null
            ? Fail<PagedTimeSlots>(404, "Chưa có hồ sơ bác sĩ", "Tài khoản chưa được liên kết với hồ sơ bác sĩ.")
            : await ListCoreAsync(query, doctorId, ct);
    }

    private async Task<AccountServiceResult<PagedTimeSlots>> ListCoreAsync(TimeSlotQuery q, Guid? owner, CancellationToken ct)
    {
        if (q.Page is < 1 or > 10000 || !DoctorScheduleValues.PageSizes.Contains(q.PageSize) ||
            q.Search?.Length > 100 || q.SortBy is not ("start" or "doctor" or "room") ||
            q.SortDirection is not ("asc" or "desc") ||
            q.Status is not (null or "" or "open" or "closed") ||
            q.Availability is not (null or "" or "available" or "full") ||
            q.From is { Year: < 2000 } || q.To == DateOnly.MaxValue ||
            (q.From.HasValue && q.To.HasValue && (q.To < q.From || q.To.Value.DayNumber - q.From.Value.DayNumber > 365)))
            return Fail<PagedTimeSlots>(400, "Bộ lọc không hợp lệ", "Vui lòng kiểm tra khoảng ngày, trạng thái và phân trang.");
        IQueryable<TimeSlot> rows = db.TimeSlots.AsNoTracking();
        if (owner.HasValue) rows = rows.Where(x => x.DoctorId == owner.Value);
        if (q.DoctorId.HasValue) rows = rows.Where(x => x.DoctorId == q.DoctorId.Value);
        if (q.DepartmentId.HasValue) rows = rows.Where(x => x.Doctor.DepartmentId == q.DepartmentId.Value);
        if (q.RoomId.HasValue) rows = rows.Where(x => x.RoomId == q.RoomId.Value);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            string search = q.Search.Trim();
            rows = rows.Where(x => x.Doctor.DisplayName.Contains(search) || x.Room.Code.Contains(search));
        }
        if (q.From.HasValue) { DateTimeOffset from = BusinessTime.ToUtc(q.From.Value, TimeOnly.MinValue); rows = rows.Where(x => x.StartAtUtc >= from); }
        if (q.To.HasValue) { DateTimeOffset to = BusinessTime.ToUtc(q.To.Value.AddDays(1), TimeOnly.MinValue); rows = rows.Where(x => x.StartAtUtc < to); }
        if (q.Status == "open") rows = rows.Where(x => x.IsActive);
        if (q.Status == "closed") rows = rows.Where(x => !x.IsActive);
        if (q.Availability == "available") rows = rows.Where(x => x.IsActive && x.BookedCount < x.Capacity);
        if (q.Availability == "full") rows = rows.Where(x => x.BookedCount >= x.Capacity);
        int count = await rows.CountAsync(ct);
        rows = (q.SortBy, q.SortDirection) switch
        {
            ("doctor", "desc") => rows.OrderByDescending(x => x.Doctor.DisplayName).ThenBy(x => x.StartAtUtc).ThenBy(x => x.Id),
            ("doctor", _) => rows.OrderBy(x => x.Doctor.DisplayName).ThenBy(x => x.StartAtUtc).ThenBy(x => x.Id),
            ("room", "desc") => rows.OrderByDescending(x => x.Room.Code).ThenBy(x => x.StartAtUtc).ThenBy(x => x.Id),
            ("room", _) => rows.OrderBy(x => x.Room.Code).ThenBy(x => x.StartAtUtc).ThenBy(x => x.Id),
            (_, "desc") => rows.OrderByDescending(x => x.StartAtUtc).ThenBy(x => x.Id),
            _ => rows.OrderBy(x => x.StartAtUtc).ThenBy(x => x.Id)
        };
        var items = await Project(rows.Skip((q.Page - 1) * q.PageSize).Take(q.PageSize)).ToArrayAsync(ct);
        IQueryable<TimeSlot> summaryRows = db.TimeSlots.AsNoTracking();
        if (owner.HasValue) summaryRows = summaryRows.Where(x => x.DoctorId == owner.Value);
        TimeSlotSummary summary = await summaryRows.GroupBy(_ => 1)
            .Select(x => new TimeSlotSummary(x.Count(), x.Count(y => y.IsActive), x.Count(y => !y.IsActive),
                x.Count(y => y.BookedCount >= y.Capacity)))
            .SingleOrDefaultAsync(ct) ?? new(0, 0, 0, 0);
        return AccountServiceResult<PagedTimeSlots>.Success(new(items, q.Page, q.PageSize, count,
            count == 0 ? 0 : (int)Math.Ceiling(count / (double)q.PageSize), summary));
    }

    public async Task<AccountServiceResult<TimeSlotItem>> GetAsync(Guid id, CancellationToken ct)
    {
        TimeSlotItem? item = await Project(db.TimeSlots.AsNoTracking().Where(x => x.Id == id)).SingleOrDefaultAsync(ct);
        return item is null ? Fail<TimeSlotItem>(404, "Không tìm thấy khung giờ", "Khung giờ khám không tồn tại.")
            : AccountServiceResult<TimeSlotItem>.Success(item);
    }

    public async Task<AccountServiceResult<TimeSlotOptions>> OptionsAsync(CancellationToken ct)
    {
        DoctorScheduleOption[] doctors = await db.Doctors.AsNoTracking().OrderBy(x => x.DisplayName)
            .Select(x => new DoctorScheduleOption(x.Id, x.DisplayName)).ToArrayAsync(ct);
        DoctorScheduleOption[] departments = await db.Departments.AsNoTracking().OrderBy(x => x.Name)
            .Select(x => new DoctorScheduleOption(x.Id, x.Name)).ToArrayAsync(ct);
        DoctorScheduleOption[] rooms = await db.Rooms.AsNoTracking().OrderBy(x => x.Code)
            .Select(x => new DoctorScheduleOption(x.Id, x.Code + " · " + x.Name)).ToArrayAsync(ct);
        TimeSlotScheduleOption[] schedules = await db.DoctorSchedules.AsNoTracking()
            .Where(x => x.IsActive && x.Doctor.IsActive && x.Doctor.Department.IsActive && x.Room.IsActive &&
                db.Users.Any(u => u.Id == x.Doctor.UserId && u.IsActive))
            .OrderBy(x => x.Doctor.DisplayName).ThenBy(x => x.DayOfWeek).ThenBy(x => x.StartTime)
            .Select(x => new TimeSlotScheduleOption(x.Id, x.Doctor.DisplayName, x.Room.Code,
                x.DayOfWeek, x.StartTime, x.EndTime)).ToArrayAsync(ct);
        return AccountServiceResult<TimeSlotOptions>.Success(new(doctors, departments, rooms, schedules));
    }

    public async Task<AccountServiceResult<TimeSlotPreviewResponse>> PreviewAsync(TimeSlotGenerationRequest request, CancellationToken ct)
    {
        AccountServiceError? validation = Validate(request);
        if (validation is not null) return AccountServiceResult<TimeSlotPreviewResponse>.Failure(validation);
        return await PlanAsync(request, ct);
    }

    public async Task<AccountServiceResult<TimeSlotGenerationResult>> GenerateAsync(
        ClaimsPrincipal user, TimeSlotGenerationRequest request, CancellationToken ct)
    {
        Guid? actor = ActorId(user);
        if (actor is null) return Fail<TimeSlotGenerationResult>(401, "Chưa xác thực", "Phiên đăng nhập không hợp lệ.");
        AccountServiceError? validation = Validate(request);
        if (validation is not null) return AccountServiceResult<TimeSlotGenerationResult>.Failure(validation);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            var preview = await PlanAsync(request, ct);
            if (!preview.Succeeded) return AccountServiceResult<TimeSlotGenerationResult>.Failure(preview.Error!);
            TimeSlotPreviewResponse plan = preview.Value!;
            if (plan.ConflictCount > 0)
                return Fail<TimeSlotGenerationResult>(409, "Khung giờ bị xung đột", "Có khung giờ trùng thời gian nhưng khác cấu hình. Không sinh một phần batch.");
            int created = 0;
            var assignment = await db.DoctorSchedules.Where(x => x.Id == request.DoctorScheduleId)
                .Select(x => new { x.DoctorId, x.RoomId }).SingleAsync(ct);
            foreach (TimeSlotPreviewItem item in plan.Items.Where(x => x.Status == "new"))
            {
                var slot = new TimeSlot(Guid.NewGuid(), request.DoctorScheduleId,
                    assignment.DoctorId, assignment.RoomId,
                    BusinessTime.ToUtc(item.Date, item.Start), BusinessTime.ToUtc(item.Date, item.End), request.Capacity);
                db.TimeSlots.Add(slot);
                created++;
            }
            if (created > 0)
            {
                Audit(actor.Value, "TimeSlotsGenerated", request.DoctorScheduleId,
                    new { request.From, request.To, request.DurationMinutes, request.Capacity, created });
                await db.SaveChangesAsync(ct);
            }
            await tx.CommitAsync(ct);
            return AccountServiceResult<TimeSlotGenerationResult>.Success(
                new(created, plan.ExistingCount, plan.PastCount, plan.RemainderMinutes));
        }
        catch (DbUpdateConcurrencyException) { return Conflict<TimeSlotGenerationResult>(); }
        catch (DbUpdateException) { return Conflict<TimeSlotGenerationResult>(); }
        catch (SqlException ex) when (ex.Number is 1205 or 3960 or 1222 or 2601 or 2627) { return Conflict<TimeSlotGenerationResult>(); }
    }

    public async Task<AccountServiceResult<TimeSlotItem>> UpdateCapacityAsync(
        ClaimsPrincipal user, Guid id, UpdateTimeSlotCapacityRequest request, CancellationToken ct)
    {
        Guid? actor = ActorId(user);
        if (actor is null) return Fail<TimeSlotItem>(401, "Chưa xác thực", "Phiên đăng nhập không hợp lệ.");
        if (request.Capacity is < 1 or > 100 || !TryVersion(request.RowVersion, out byte[]? version))
            return Fail<TimeSlotItem>(400, "Dữ liệu không hợp lệ", "Kiểm tra sức chứa và phiên bản dữ liệu.");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            TimeSlot? slot = await db.TimeSlots.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (slot is null) return Fail<TimeSlotItem>(404, "Không tìm thấy khung giờ", "Khung giờ khám không tồn tại.");
            if (slot.StartAtUtc <= clock.GetUtcNow())
                return Fail<TimeSlotItem>(409, "Khung giờ đã bắt đầu", "Không thay đổi sức chứa của khung giờ đã bắt đầu.");
            if (!slot.RowVersion.SequenceEqual(version!)) return Conflict<TimeSlotItem>();
            if (request.Capacity < slot.BookedCount)
                return Fail<TimeSlotItem>(409, "Sức chứa không đủ", "Sức chứa không thể thấp hơn số chỗ đã đặt.");
            db.Entry(slot).Property(x => x.RowVersion).OriginalValue = version!;
            slot.SetCapacity(request.Capacity);
            Audit(actor.Value, "TimeSlotCapacityUpdated", id, new { request.Capacity });
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return await GetAsync(id, ct);
        }
        catch (DbUpdateConcurrencyException) { return Conflict<TimeSlotItem>(); }
        catch (DbUpdateException) { return Conflict<TimeSlotItem>(); }
        catch (SqlException ex) when (ex.Number is 1205 or 3960 or 1222) { return Conflict<TimeSlotItem>(); }
    }

    public async Task<AccountServiceResult> SetOpenAsync(ClaimsPrincipal user, Guid id, bool open, CancellationToken ct)
    {
        Guid? actor = ActorId(user);
        if (actor is null) return AccountServiceResult.Failure(new(401, "Chưa xác thực", "Phiên đăng nhập không hợp lệ."));
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            TimeSlot? slot = await db.TimeSlots.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (slot is null) return AccountServiceResult.Failure(new(404, "Không tìm thấy khung giờ", "Khung giờ khám không tồn tại."));
            if (slot.IsActive == open) return AccountServiceResult.Success();
            if (slot.StartAtUtc <= clock.GetUtcNow()) return Error(409, "Khung giờ đã bắt đầu", "Không thay đổi trạng thái của khung giờ đã bắt đầu.");
            if (open)
            {
                bool valid = await db.DoctorSchedules.AnyAsync(x => x.Id == slot.DoctorScheduleId && x.IsActive &&
                    x.DoctorId == slot.DoctorId && x.RoomId == slot.RoomId && x.Doctor.IsActive &&
                    x.Doctor.Department.IsActive && db.Users.Any(u => u.Id == x.Doctor.UserId && u.IsActive) &&
                    x.Room.IsActive, ct);
                if (!valid) return Error(409, "Lịch không khả dụng", "Lịch, bác sĩ, chuyên khoa hoặc phòng khám đã ngừng hoạt động.");
                bool overlap = await db.TimeSlots.AnyAsync(x => x.Id != id && x.IsActive &&
                    (x.DoctorId == slot.DoctorId || x.RoomId == slot.RoomId) &&
                    x.StartAtUtc < slot.EndAtUtc && slot.StartAtUtc < x.EndAtUtc, ct);
                if (overlap) return Error(409, "Trùng khung giờ", "Bác sĩ hoặc phòng khám đã có khung giờ giao nhau.");
                slot.Open();
            }
            else
            {
                if (await db.Appointments.AnyAsync(x => x.TimeSlotId == id, ct))
                    return Error(409, "Đã có lịch hẹn", "Không đóng khung giờ đã có lịch hẹn.");
                slot.Close();
            }
            Audit(actor.Value, open ? "TimeSlotOpened" : "TimeSlotClosed", id, new { slot.DoctorScheduleId });
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return AccountServiceResult.Success();
        }
        catch (DbUpdateConcurrencyException) { return AccountServiceResult.Failure(ConflictError()); }
        catch (DbUpdateException) { return AccountServiceResult.Failure(ConflictError()); }
        catch (SqlException ex) when (ex.Number is 1205 or 3960 or 1222) { return AccountServiceResult.Failure(ConflictError()); }
    }

    private async Task<AccountServiceResult<TimeSlotPreviewResponse>> PlanAsync(TimeSlotGenerationRequest r, CancellationToken ct)
    {
        DoctorSchedule? schedule = await db.DoctorSchedules.AsNoTracking().Include(x => x.Doctor).Include(x => x.Room)
            .SingleOrDefaultAsync(x => x.Id == r.DoctorScheduleId, ct);
        if (schedule is null) return Fail<TimeSlotPreviewResponse>(404, "Không tìm thấy lịch", "Lịch làm việc không tồn tại.");
        bool available = schedule.IsActive && schedule.Doctor.IsActive && schedule.Room.IsActive &&
            await db.Departments.AnyAsync(x => x.Id == schedule.Doctor.DepartmentId && x.IsActive, ct) &&
            await db.Users.AnyAsync(x => x.Id == schedule.Doctor.UserId && x.IsActive, ct);
        if (!available) return Fail<TimeSlotPreviewResponse>(409, "Lịch không khả dụng", "Lịch, bác sĩ, chuyên khoa hoặc phòng khám đã ngừng hoạt động.");
        TimeSlotPlan plan = TimeSlotPlanner.Plan(schedule, r.From, r.To, r.DurationMinutes, clock.GetUtcNow());
        DateTimeOffset fromUtc = BusinessTime.ToUtc(r.From, TimeOnly.MinValue);
        DateTimeOffset toUtc = BusinessTime.ToUtc(r.To.AddDays(1), TimeOnly.MinValue);
        TimeSlot[] existing = await db.TimeSlots.AsNoTracking().Where(x =>
            (x.DoctorId == schedule.DoctorId || x.RoomId == schedule.RoomId) &&
            x.StartAtUtc < toUtc && x.EndAtUtc > fromUtc).ToArrayAsync(ct);
        var items = new List<TimeSlotPreviewItem>();
        int newCount = 0, existingCount = 0, conflictCount = 0;
        foreach (PlannedTimeSlot candidate in plan.Slots)
        {
            TimeSlot[] intersecting = existing.Where(x => x.StartAtUtc < candidate.EndUtc && candidate.StartUtc < x.EndAtUtc).ToArray();
            string status;
            if (intersecting.Length == 0) { status = "new"; newCount++; }
            else if (intersecting.Length == 1 && intersecting[0].DoctorScheduleId == schedule.Id &&
                intersecting[0].DoctorId == schedule.DoctorId && intersecting[0].RoomId == schedule.RoomId &&
                intersecting[0].StartAtUtc == candidate.StartUtc && intersecting[0].EndAtUtc == candidate.EndUtc &&
                intersecting[0].Capacity == r.Capacity)
            { status = "existing"; existingCount++; }
            else { status = "conflict"; conflictCount++; }
            items.Add(new(candidate.Date, candidate.Start, candidate.End, status));
        }
        return AccountServiceResult<TimeSlotPreviewResponse>.Success(new(schedule.Id, schedule.Doctor.DisplayName,
            schedule.Room.Name, r.From, r.To, r.DurationMinutes, r.Capacity, newCount, existingCount, conflictCount,
            plan.SkippedPast, plan.RemainderMinutes, newCount * r.Capacity, items));
    }

    private static IQueryable<TimeSlotItem> Project(IQueryable<TimeSlot> rows) =>
        rows.Select(x => new TimeSlotItem(x.Id, x.DoctorScheduleId, x.DoctorId, x.Doctor.DisplayName,
            x.Doctor.DepartmentId, x.Doctor.Department.Name, x.RoomId, x.Room.Code, x.Room.Name,
            x.StartAtUtc, x.EndAtUtc, x.Capacity, x.BookedCount, x.Capacity - x.BookedCount,
            x.IsActive, Convert.ToBase64String(x.RowVersion)));
    private void Audit(Guid actor, string action, Guid resourceId, object data) => db.AuditLogs.Add(
        new AuditLog(Guid.NewGuid(), actor, action, "TimeSlot", resourceId.ToString(),
            clock.GetUtcNow(), JsonSerializer.Serialize(data)));
    private static AccountServiceError? Validate(TimeSlotGenerationRequest r)
    {
        if (r.DoctorScheduleId == Guid.Empty || r.From.Year < 2000 || r.To == DateOnly.MaxValue ||
            r.To < r.From || r.To.DayNumber - r.From.DayNumber >= 30 ||
            !TimeSlotPlanner.AllowedDurations.Contains(r.DurationMinutes) || r.Capacity is < 1 or > 100)
            return new(400, "Dữ liệu không hợp lệ", "Chọn lịch, khoảng ngày tối đa 30 ngày, thời lượng và sức chứa hợp lệ.");
        return null;
    }
    private static bool TryVersion(string? value, out byte[]? bytes)
    {
        if (string.IsNullOrWhiteSpace(value)) { bytes = null; return false; }
        try { bytes = Convert.FromBase64String(value); return bytes.Length == 8; }
        catch (FormatException) { bytes = null; return false; }
    }
    private static Guid? ActorId(ClaimsPrincipal user) => Guid.TryParse(user.FindFirstValue(JwtRegisteredClaimNames.Sub), out Guid id) ? id : null;
    private static AccountServiceResult Error(int code, string title, string detail) => AccountServiceResult.Failure(new(code, title, detail));
    private static AccountServiceResult<T> Fail<T>(int code, string title, string detail) => AccountServiceResult<T>.Failure(new(code, title, detail));
    private static AccountServiceError ConflictError() => new(409, "Xung đột dữ liệu", "Dữ liệu vừa thay đổi. Vui lòng tải lại.");
    private static AccountServiceResult<T> Conflict<T>() => AccountServiceResult<T>.Failure(ConflictError());
}
