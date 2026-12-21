using MediQueue.Appointment.Api.Services;
using MediQueue.Contracts.Discovery;
using MediQueue.Domain.Doctors;
using MediQueue.Domain.Scheduling;
using MediQueue.Domain.Time;
using MediQueue.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MediQueue.Appointment.Api.Services.Discovery;

public sealed class DoctorDiscoveryService(MediQueueDbContext db, TimeProvider clock) : IDoctorDiscoveryService
{
    private static readonly int[] PageSizes = [10, 20, 50];

    public async Task<AccountServiceResult<DoctorDiscoveryPage>> SearchAsync(DoctorDiscoveryQuery q, CancellationToken ct)
    {
        DateOnly today = BusinessTime.GetVietnamServiceDate(clock.GetUtcNow());
        if (q.Page is < 1 or > 10000 || !PageSizes.Contains(q.PageSize) ||
            q.Keyword?.Length > 100 || q.Date == DateOnly.MaxValue ||
            (q.Date.HasValue && (q.Date < today || q.Date > today.AddDays(365))))
            return Fail<DoctorDiscoveryPage>(400, "Bộ lọc không hợp lệ", "Kiểm tra từ khóa, ngày khám và phân trang.");
        DateOnly selected = q.Date ?? today;
        DateTimeOffset from = BusinessTime.ToUtc(selected, TimeOnly.MinValue);
        DateTimeOffset to = BusinessTime.ToUtc(selected.AddDays(q.Date.HasValue ? 1 : 30), TimeOnly.MinValue);
        DateTimeOffset now = clock.GetUtcNow();

        IQueryable<Doctor> doctors = db.Doctors.AsNoTracking().Where(d => d.IsActive && d.Department.IsActive &&
            db.Users.Any(u => u.Id == d.UserId && u.IsActive));
        if (!string.IsNullOrWhiteSpace(q.Keyword))
        {
            string keyword = q.Keyword.Trim();
            doctors = doctors.Where(d => d.DisplayName.Contains(keyword));
        }
        if (q.DepartmentId.HasValue) doctors = doctors.Where(d => d.DepartmentId == q.DepartmentId.Value);
        if (q.RoomId.HasValue)
            doctors = doctors.Where(d => d.Schedules.Any(s => s.IsActive && s.RoomId == q.RoomId.Value && s.Room.IsActive));
        if (q.Date.HasValue)
            doctors = doctors.Where(d => d.TimeSlots.Any(s => s.StartAtUtc >= from && s.StartAtUtc < to &&
                (!q.RoomId.HasValue || s.RoomId == q.RoomId.Value)));
        if (q.HasAvailability.HasValue)
        {
            if (q.HasAvailability.Value)
                doctors = doctors.Where(d => d.TimeSlots.Any(s => s.StartAtUtc >= from && s.StartAtUtc < to &&
                    s.StartAtUtc > now && s.IsActive && s.DoctorSchedule.IsActive && s.Room.IsActive &&
                    s.BookedCount >= 0 && s.BookedCount < s.Capacity && s.DoctorSchedule.DoctorId == d.Id &&
                    s.DoctorSchedule.RoomId == s.RoomId && (!q.RoomId.HasValue || s.RoomId == q.RoomId.Value)));
            else
                doctors = doctors.Where(d => !d.TimeSlots.Any(s => s.StartAtUtc >= from && s.StartAtUtc < to &&
                    s.StartAtUtc > now && s.IsActive && s.DoctorSchedule.IsActive && s.Room.IsActive &&
                    s.BookedCount >= 0 && s.BookedCount < s.Capacity && s.DoctorSchedule.DoctorId == d.Id &&
                    s.DoctorSchedule.RoomId == s.RoomId && (!q.RoomId.HasValue || s.RoomId == q.RoomId.Value)));
        }
        int count = await doctors.CountAsync(ct);
        DiscoverableDoctor[] items = await doctors.OrderBy(d => d.DisplayName).ThenBy(d => d.Id)
            .Skip((q.Page - 1) * q.PageSize).Take(q.PageSize)
            .Select(d => new DiscoverableDoctor(d.Id, d.DisplayName, d.DepartmentId, d.Department.Name,
                d.TimeSlots.Any(s => s.StartAtUtc >= from && s.StartAtUtc < to && s.StartAtUtc > now &&
                    s.IsActive && s.DoctorSchedule.IsActive && s.Room.IsActive && s.BookedCount >= 0 &&
                    s.BookedCount < s.Capacity && s.DoctorSchedule.DoctorId == d.Id &&
                    s.DoctorSchedule.RoomId == s.RoomId && (!q.RoomId.HasValue || s.RoomId == q.RoomId.Value)),
                d.TimeSlots.Where(s => s.StartAtUtc >= from && s.StartAtUtc < to && s.StartAtUtc > now &&
                    s.IsActive && s.DoctorSchedule.IsActive && s.Room.IsActive && s.BookedCount >= 0 &&
                    s.BookedCount < s.Capacity && s.DoctorSchedule.DoctorId == d.Id &&
                    s.DoctorSchedule.RoomId == s.RoomId && (!q.RoomId.HasValue || s.RoomId == q.RoomId.Value))
                    .OrderBy(s => s.StartAtUtc).Select(s => (DateTimeOffset?)s.StartAtUtc).FirstOrDefault(),
                d.TimeSlots.Where(s => s.StartAtUtc >= from && s.StartAtUtc < to && s.StartAtUtc > now &&
                    s.IsActive && s.DoctorSchedule.IsActive && s.Room.IsActive && s.BookedCount >= 0 &&
                    s.BookedCount < s.Capacity && s.DoctorSchedule.DoctorId == d.Id &&
                    s.DoctorSchedule.RoomId == s.RoomId && (!q.RoomId.HasValue || s.RoomId == q.RoomId.Value))
                    .OrderBy(s => s.StartAtUtc).Select(s => s.Room.Name).FirstOrDefault()))
            .ToArrayAsync(ct);
        DiscoveryOption[] departments = await db.Departments.AsNoTracking().Where(x => x.IsActive)
            .OrderBy(x => x.Name).Select(x => new DiscoveryOption(x.Id, x.Name)).ToArrayAsync(ct);
        DiscoveryOption[] rooms = await db.Rooms.AsNoTracking()
            .Where(x => x.IsActive && x.DoctorSchedules.Any(s => s.IsActive && s.Doctor.IsActive &&
                s.Doctor.Department.IsActive && db.Users.Any(u => u.Id == s.Doctor.UserId && u.IsActive)))
            .OrderBy(x => x.Code).Select(x => new DiscoveryOption(x.Id, x.Name)).ToArrayAsync(ct);
        return AccountServiceResult<DoctorDiscoveryPage>.Success(new(items, q.Page, q.PageSize, count,
            count == 0 ? 0 : (int)Math.Ceiling(count / (double)q.PageSize), departments, rooms));
    }

    public async Task<AccountServiceResult<DoctorAvailableSlotsPage>> SlotsAsync(Guid doctorId, AvailableSlotsQuery q, CancellationToken ct)
    {
        DateOnly today = BusinessTime.GetVietnamServiceDate(clock.GetUtcNow());
        if (doctorId == Guid.Empty || q.Page is < 1 or > 10000 || !PageSizes.Contains(q.PageSize) ||
            (q.Date.HasValue && (q.FromDate.HasValue || q.ToDate.HasValue)) ||
            (q.FromDate.HasValue != q.ToDate.HasValue))
            return Fail<DoctorAvailableSlotsPage>(400, "Bộ lọc không hợp lệ", "Chọn một ngày hoặc một khoảng ngày hợp lệ.");
        DateOnly fromDate = q.Date ?? q.FromDate ?? today;
        DateOnly toDate = q.Date ?? q.ToDate ?? fromDate;
        if (fromDate.Year < 2000 || toDate == DateOnly.MaxValue || toDate < fromDate ||
            toDate.DayNumber - fromDate.DayNumber >= 30 || toDate > today.AddDays(365))
            return Fail<DoctorAvailableSlotsPage>(400, "Khoảng ngày không hợp lệ", "Chỉ tra cứu tối đa 30 ngày trong một yêu cầu.");

        var doctor = await db.Doctors.AsNoTracking()
            .Where(d => d.Id == doctorId && d.IsActive && d.Department.IsActive &&
                db.Users.Any(u => u.Id == d.UserId && u.IsActive))
            .Select(d => new { d.Id, d.DisplayName, DepartmentName = d.Department.Name })
            .SingleOrDefaultAsync(ct);
        if (doctor is null) return Fail<DoctorAvailableSlotsPage>(404, "Không tìm thấy bác sĩ", "Bác sĩ không khả dụng để tra cứu.");

        DateTimeOffset from = BusinessTime.ToUtc(fromDate, TimeOnly.MinValue);
        DateTimeOffset to = BusinessTime.ToUtc(toDate.AddDays(1), TimeOnly.MinValue);
        DateTimeOffset now = clock.GetUtcNow();
        IQueryable<TimeSlot> slots = db.TimeSlots.AsNoTracking().Where(s =>
            s.DoctorId == doctorId && s.StartAtUtc >= from && s.StartAtUtc < to);
        if (q.RoomId.HasValue) slots = slots.Where(s => s.RoomId == q.RoomId.Value);
        if (!q.IncludeUnavailable)
            slots = slots.Where(s => s.StartAtUtc > now && s.IsActive && s.DoctorSchedule.IsActive &&
                s.Room.IsActive && s.BookedCount >= 0 && s.BookedCount < s.Capacity &&
                s.DoctorSchedule.DoctorId == doctorId && s.DoctorSchedule.RoomId == s.RoomId);
        int count = await slots.CountAsync(ct);
        var rows = await slots.OrderBy(s => s.StartAtUtc).ThenBy(s => s.Id)
            .Skip((q.Page - 1) * q.PageSize).Take(q.PageSize)
            .Select(s => new
            {
                s.Id,
                s.DoctorId,
                s.StartAtUtc,
                s.EndAtUtc,
                s.RoomId,
                RoomName = s.Room.Name,
                RoomLocation = s.Room.Location,
                s.Capacity,
                s.BookedCount,
                s.IsActive,
                RoomActive = s.Room.IsActive,
                ScheduleActive = s.DoctorSchedule.IsActive,
                ScheduleDoctorId = s.DoctorSchedule.DoctorId,
                ScheduleRoomId = s.DoctorSchedule.RoomId
            }).ToArrayAsync(ct);
        DiscoverableTimeSlot[] items = rows.Select(s =>
        {
            var (date, startTime) = BusinessTime.ToVietnam(s.StartAtUtc);
            var (_, endTime) = BusinessTime.ToVietnam(s.EndAtUtc);
            TimeSlotAvailabilityResult availability = TimeSlotAvailability.Evaluate(
                s.StartAtUtc, now, s.Capacity, s.BookedCount, s.IsActive, s.ScheduleActive,
                true, true, true, s.RoomActive,
                s.ScheduleDoctorId == doctorId && s.ScheduleRoomId == s.RoomId);
            return new DiscoverableTimeSlot(s.Id, doctorId, doctor.DisplayName, doctor.DepartmentName,
                s.RoomId, s.RoomName, date, startTime, endTime, s.Capacity, s.BookedCount,
                availability.RemainingCapacity, availability.IsAvailable,
                availability.HasCapacityInvariantViolation, s.RoomLocation);
        }).ToArray();
        return AccountServiceResult<DoctorAvailableSlotsPage>.Success(new(doctorId, doctor.DisplayName,
            doctor.DepartmentName, fromDate, toDate, items, q.Page, q.PageSize, count,
            count == 0 ? 0 : (int)Math.Ceiling(count / (double)q.PageSize)));
    }

    private static AccountServiceResult<T> Fail<T>(int status, string title, string detail) =>
        AccountServiceResult<T>.Failure(new(status, title, detail));
}
