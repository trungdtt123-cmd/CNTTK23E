using System.Data;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text.Json;
using MediQueue.Contracts.Scheduling;
using MediQueue.Domain.Scheduling;
using MediQueue.Infrastructure.Persistence;
using MediQueue.Infrastructure.Persistence.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace MediQueue.Appointment.Api.Services.Scheduling;

public sealed class DoctorScheduleService(MediQueueDbContext db, TimeProvider clock) : IDoctorScheduleService
{
    public Task<AccountServiceResult<PagedDoctorSchedules>> ListAsync(DoctorScheduleQuery query, CancellationToken ct) =>
        ListCoreAsync(query, null, ct);

    public async Task<AccountServiceResult<PagedDoctorSchedules>> MineAsync(ClaimsPrincipal user, DoctorScheduleQuery query, CancellationToken ct)
    {
        Guid? userId = ActorId(user);
        if (userId is null) return Fail<PagedDoctorSchedules>(401, "Chưa xác thực", "Phiên đăng nhập không hợp lệ.");
        Guid? doctorId = await db.Doctors.AsNoTracking().Where(x => x.UserId == userId).Select(x => (Guid?)x.Id).SingleOrDefaultAsync(ct);
        if (doctorId is null) return Fail<PagedDoctorSchedules>(404, "Chưa có hồ sơ bác sĩ", "Tài khoản chưa được liên kết với hồ sơ bác sĩ.");
        return await ListCoreAsync(query, doctorId, ct);
    }

    private async Task<AccountServiceResult<PagedDoctorSchedules>> ListCoreAsync(DoctorScheduleQuery q, Guid? owner, CancellationToken ct)
    {
        if (q.Page is < 1 or > 10000 || !DoctorScheduleValues.PageSizes.Contains(q.PageSize) ||
            q.Search?.Length > 100 ||
            !DoctorScheduleValues.SortFields.Contains(q.SortBy, StringComparer.Ordinal) ||
            q.SortDirection is not ("asc" or "desc") ||
            (q.DayOfWeek.HasValue && !Enum.IsDefined(q.DayOfWeek.Value)) ||
            (!string.IsNullOrWhiteSpace(q.Status) && q.Status is not ("active" or "inactive")))
            return Fail<PagedDoctorSchedules>(400, "Bộ lọc không hợp lệ", "Vui lòng kiểm tra ngày, phân trang, trạng thái và thứ tự sắp xếp.");
        IQueryable<DoctorSchedule> rows = db.DoctorSchedules.AsNoTracking();
        if (owner.HasValue) rows = rows.Where(x => x.DoctorId == owner.Value);
        if (q.DepartmentId.HasValue) rows = rows.Where(x => x.Doctor.DepartmentId == q.DepartmentId.Value);
        if (q.DoctorId.HasValue) rows = rows.Where(x => x.DoctorId == q.DoctorId.Value);
        if (q.RoomId.HasValue) rows = rows.Where(x => x.RoomId == q.RoomId.Value);
        if (q.DayOfWeek.HasValue) rows = rows.Where(x => x.DayOfWeek == q.DayOfWeek.Value);
        if (q.Status == "active") rows = rows.Where(x => x.IsActive);
        if (q.Status == "inactive") rows = rows.Where(x => !x.IsActive);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            string search = q.Search.Trim();
            rows = rows.Where(x => x.Doctor.DisplayName.Contains(search) || x.Room.Code.Contains(search));
        }
        int count = await rows.CountAsync(ct);
        rows = (q.SortBy, q.SortDirection) switch
        {
            ("doctor", "desc") => rows.OrderByDescending(x => x.Doctor.DisplayName).ThenBy(x => x.Id),
            ("doctor", _) => rows.OrderBy(x => x.Doctor.DisplayName).ThenBy(x => x.Id),
            ("room", "desc") => rows.OrderByDescending(x => x.Room.Code).ThenBy(x => x.Id),
            ("room", _) => rows.OrderBy(x => x.Room.Code).ThenBy(x => x.Id),
            ("start", "desc") => rows.OrderByDescending(x => x.StartTime).ThenBy(x => x.Id),
            ("start", _) => rows.OrderBy(x => x.StartTime).ThenBy(x => x.Id),
            ("status", "desc") => rows.OrderByDescending(x => x.IsActive).ThenBy(x => x.Id),
            ("status", _) => rows.OrderBy(x => x.IsActive).ThenBy(x => x.Id),
            (_, "desc") => rows.OrderByDescending(x => x.DayOfWeek).ThenByDescending(x => x.StartTime).ThenBy(x => x.Id),
            _ => rows.OrderBy(x => x.DayOfWeek).ThenBy(x => x.StartTime).ThenBy(x => x.Id)
        };
        DoctorScheduleItem[] items = await Project(rows.Skip((q.Page - 1) * q.PageSize).Take(q.PageSize)).ToArrayAsync(ct);
        IQueryable<DoctorSchedule> summaryRows = db.DoctorSchedules.AsNoTracking();
        if (owner.HasValue) summaryRows = summaryRows.Where(x => x.DoctorId == owner.Value);
        DoctorScheduleSummary summary = await summaryRows.GroupBy(_ => 1)
            .Select(x => new DoctorScheduleSummary(x.Count(), x.Count(y => y.IsActive), x.Count(y => !y.IsActive)))
            .SingleOrDefaultAsync(ct) ?? new(0, 0, 0);
        return AccountServiceResult<PagedDoctorSchedules>.Success(new(items, q.Page, q.PageSize, count,
            count == 0 ? 0 : (int)Math.Ceiling(count / (double)q.PageSize), summary));
    }

    public async Task<AccountServiceResult<DoctorScheduleItem>> GetAsync(Guid id, CancellationToken ct)
    {
        DoctorScheduleItem? item = await Project(db.DoctorSchedules.AsNoTracking().Where(x => x.Id == id)).SingleOrDefaultAsync(ct);
        return item is null ? Fail<DoctorScheduleItem>(404, "Không tìm thấy lịch", "Lịch làm việc không tồn tại.") : AccountServiceResult<DoctorScheduleItem>.Success(item);
    }

    public async Task<AccountServiceResult<DoctorScheduleOptions>> OptionsAsync(CancellationToken ct)
    {
        DoctorScheduleOption[] doctors = await db.Doctors.AsNoTracking()
            .Where(x => x.IsActive && x.Department.IsActive && db.Users.Any(u => u.Id == x.UserId && u.IsActive))
            .OrderBy(x => x.DisplayName).Select(x => new DoctorScheduleOption(x.Id, x.DisplayName)).ToArrayAsync(ct);
        DoctorScheduleOption[] rooms = await db.Rooms.AsNoTracking().Where(x => x.IsActive)
            .OrderBy(x => x.Code).Select(x => new DoctorScheduleOption(x.Id, x.Code + " · " + x.Name)).ToArrayAsync(ct);
        DoctorScheduleOption[] departments = await db.Departments.AsNoTracking().Where(x => x.IsActive)
            .OrderBy(x => x.Name).Select(x => new DoctorScheduleOption(x.Id, x.Name)).ToArrayAsync(ct);
        return AccountServiceResult<DoctorScheduleOptions>.Success(new(doctors, rooms, departments));
    }

    public async Task<AccountServiceResult<DoctorScheduleItem>> CreateAsync(ClaimsPrincipal user, SaveDoctorScheduleRequest request, CancellationToken ct)
    {
        Guid? actor = ActorId(user);
        if (actor is null) return Fail<DoctorScheduleItem>(401, "Chưa xác thực", "Phiên đăng nhập không hợp lệ.");
        if (!Valid(request)) return Invalid<DoctorScheduleItem>();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            AccountServiceError? error = await CheckDependenciesAsync(request, ct) ?? await CheckOverlapAsync(null, request, ct);
            if (error is not null) return AccountServiceResult<DoctorScheduleItem>.Failure(error);
            var schedule = new DoctorSchedule(Guid.NewGuid(), request.DoctorId, request.RoomId, request.DayOfWeek, request.StartTime, request.EndTime);
            db.DoctorSchedules.Add(schedule);
            Audit(actor.Value, "DoctorScheduleCreated", schedule);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return await GetAsync(schedule.Id, ct);
        }
        catch (DbUpdateConcurrencyException) { return Conflict<DoctorScheduleItem>(); }
        catch (DbUpdateException) { return Conflict<DoctorScheduleItem>(); }
        catch (SqlException ex) when (ex.Number is 1205 or 3960 or 1222 or 2601 or 2627) { return Conflict<DoctorScheduleItem>(); }
    }

    public async Task<AccountServiceResult<DoctorScheduleItem>> UpdateAsync(ClaimsPrincipal user, Guid id, SaveDoctorScheduleRequest request, CancellationToken ct)
    {
        Guid? actor = ActorId(user);
        if (actor is null) return Fail<DoctorScheduleItem>(401, "Chưa xác thực", "Phiên đăng nhập không hợp lệ.");
        if (!Valid(request)) return Invalid<DoctorScheduleItem>();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            DoctorSchedule? schedule = await db.DoctorSchedules.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (schedule is null) return Fail<DoctorScheduleItem>(404, "Không tìm thấy lịch", "Lịch làm việc không tồn tại.");
            if (await HasSlotsAsync(id, ct)) return Linked<DoctorScheduleItem>();
            AccountServiceError? error = await CheckDependenciesAsync(request, ct);
            if (error is null && schedule.IsActive) error = await CheckOverlapAsync(id, request, ct);
            if (error is not null) return AccountServiceResult<DoctorScheduleItem>.Failure(error);
            schedule.Update(request.DoctorId, request.RoomId, request.DayOfWeek, request.StartTime, request.EndTime);
            Audit(actor.Value, "DoctorScheduleUpdated", schedule);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return await GetAsync(id, ct);
        }
        catch (DbUpdateConcurrencyException) { return Conflict<DoctorScheduleItem>(); }
        catch (DbUpdateException) { return Conflict<DoctorScheduleItem>(); }
        catch (SqlException ex) when (ex.Number is 1205 or 3960 or 1222 or 2601 or 2627) { return Conflict<DoctorScheduleItem>(); }
    }

    public async Task<AccountServiceResult> SetActiveAsync(ClaimsPrincipal user, Guid id, bool active, CancellationToken ct)
    {
        Guid? actor = ActorId(user);
        if (actor is null) return AccountServiceResult.Failure(new(401, "Chưa xác thực", "Phiên đăng nhập không hợp lệ."));
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            DoctorSchedule? schedule = await db.DoctorSchedules.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (schedule is null) return AccountServiceResult.Failure(new(404, "Không tìm thấy lịch", "Lịch làm việc không tồn tại."));
            if (schedule.IsActive == active) return AccountServiceResult.Success();
            if (!active && await HasSlotsAsync(id, ct)) return AccountServiceResult.Failure(new(409, "Lịch đã được sử dụng", "Lịch đã có khung giờ hoặc lịch hẹn liên kết."));
            if (active)
            {
                var request = new SaveDoctorScheduleRequest(schedule.DoctorId, schedule.RoomId, schedule.DayOfWeek, schedule.StartTime, schedule.EndTime);
                AccountServiceError? error = await CheckDependenciesAsync(request, ct) ?? await CheckOverlapAsync(id, request, ct);
                if (error is not null) return AccountServiceResult.Failure(error);
                schedule.Activate();
            }
            else schedule.Deactivate();
            Audit(actor.Value, active ? "DoctorScheduleActivated" : "DoctorScheduleDeactivated", schedule);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return AccountServiceResult.Success();
        }
        catch (DbUpdateConcurrencyException) { return Conflict(); }
        catch (DbUpdateException) { return Conflict(); }
        catch (SqlException ex) when (ex.Number is 1205 or 3960 or 1222 or 2601 or 2627) { return Conflict(); }
    }

    private async Task<AccountServiceError?> CheckDependenciesAsync(SaveDoctorScheduleRequest r, CancellationToken ct)
    {
        bool doctor = await db.Doctors.AnyAsync(x => x.Id == r.DoctorId && x.IsActive && x.Department.IsActive &&
            db.Users.Any(u => u.Id == x.UserId && u.IsActive), ct);
        if (!doctor) return new(400, "Bác sĩ không khả dụng", "Bác sĩ, tài khoản hoặc chuyên khoa chưa hoạt động.");
        if (!await db.Rooms.AnyAsync(x => x.Id == r.RoomId && x.IsActive, ct))
            return new(400, "Phòng khám không khả dụng", "Phòng khám không tồn tại hoặc đã ngừng hoạt động.");
        return null;
    }

    private async Task<AccountServiceError?> CheckOverlapAsync(Guid? id, SaveDoctorScheduleRequest r, CancellationToken ct)
    {
        bool overlap = await db.DoctorSchedules.AnyAsync(x => x.IsActive && x.Id != id &&
            x.DayOfWeek == r.DayOfWeek && x.StartTime < r.EndTime && r.StartTime < x.EndTime &&
            (x.DoctorId == r.DoctorId || x.RoomId == r.RoomId), ct);
        return overlap ? new(409, "Trùng lịch làm việc", "Bác sĩ hoặc phòng khám đã có lịch trong khoảng giờ này.") : null;
    }

    private Task<bool> HasSlotsAsync(Guid id, CancellationToken ct) =>
        db.TimeSlots.AnyAsync(x => x.DoctorScheduleId == id, ct);

    private static IQueryable<DoctorScheduleItem> Project(IQueryable<DoctorSchedule> rows) =>
        rows.Select(x => new DoctorScheduleItem(x.Id, x.DoctorId, x.Doctor.DisplayName,
            x.Doctor.DepartmentId, x.Doctor.Department.Name, x.RoomId, x.Room.Code,
            x.Room.Name, x.DayOfWeek, x.StartTime, x.EndTime, x.IsActive, x.TimeSlots.Count));
    private void Audit(Guid actor, string action, DoctorSchedule x) => db.AuditLogs.Add(new AuditLog(
        Guid.NewGuid(), actor, action, "DoctorSchedule", x.Id.ToString(), clock.GetUtcNow(),
        JsonSerializer.Serialize(new { x.DoctorId, x.RoomId, x.DayOfWeek, x.StartTime, x.EndTime, x.IsActive })));
    private static Guid? ActorId(ClaimsPrincipal user) => Guid.TryParse(user.FindFirstValue(JwtRegisteredClaimNames.Sub), out Guid id) ? id : null;
    private static bool Valid(SaveDoctorScheduleRequest r) => r.DoctorId != Guid.Empty && r.RoomId != Guid.Empty &&
        Enum.IsDefined(r.DayOfWeek) && r.EndTime > r.StartTime &&
        r.StartTime.Ticks % TimeSpan.TicksPerSecond == 0 && r.EndTime.Ticks % TimeSpan.TicksPerSecond == 0;
    private static AccountServiceResult<T> Invalid<T>() => Fail<T>(400, "Thời gian không hợp lệ", "Chọn bác sĩ, phòng khám, thứ trong tuần và khoảng giờ hợp lệ.");
    private static AccountServiceResult<T> Linked<T>() => Fail<T>(409, "Lịch đã được sử dụng", "Lịch đã có khung giờ hoặc lịch hẹn liên kết.");
    private static AccountServiceResult<T> Conflict<T>() => Fail<T>(409, "Xung đột dữ liệu", "Lịch vừa thay đổi hoặc có thao tác đồng thời. Vui lòng tải lại.");
    private static AccountServiceResult Conflict() => AccountServiceResult.Failure(new(409, "Xung đột dữ liệu", "Lịch vừa thay đổi hoặc có thao tác đồng thời. Vui lòng tải lại."));
    private static AccountServiceResult<T> Fail<T>(int status, string title, string detail) => AccountServiceResult<T>.Failure(new(status, title, detail));
}
