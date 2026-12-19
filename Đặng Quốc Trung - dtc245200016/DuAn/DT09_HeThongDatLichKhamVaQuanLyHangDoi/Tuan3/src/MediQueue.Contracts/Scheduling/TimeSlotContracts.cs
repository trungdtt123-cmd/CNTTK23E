using System.ComponentModel.DataAnnotations;

namespace MediQueue.Contracts.Scheduling;

public sealed record TimeSlotQuery(
    string? Search = null, Guid? DoctorId = null, Guid? DepartmentId = null, Guid? RoomId = null,
    DateOnly? From = null, DateOnly? To = null, string? Status = null, string? Availability = null,
    string SortBy = "start", string SortDirection = "asc", int Page = 1, int PageSize = 10);

public sealed record TimeSlotItem(
    Guid Id, Guid DoctorScheduleId, Guid DoctorId, string DoctorName, Guid DepartmentId,
    string DepartmentName, Guid RoomId, string RoomCode, string RoomName,
    DateTimeOffset StartAtUtc, DateTimeOffset EndAtUtc, int Capacity, int BookedCount,
    int RemainingCapacity, bool IsActive, string RowVersion);

public sealed record TimeSlotSummary(int Total, int Open, int Closed, int Full);
public sealed record TimeSlotScheduleOption(Guid Id, string DoctorName, string RoomCode, DayOfWeek DayOfWeek, TimeOnly Start, TimeOnly End);
public sealed record TimeSlotOptions(
    IReadOnlyList<DoctorScheduleOption> Doctors, IReadOnlyList<DoctorScheduleOption> Departments,
    IReadOnlyList<DoctorScheduleOption> Rooms, IReadOnlyList<TimeSlotScheduleOption> Schedules);
public sealed record PagedTimeSlots(
    IReadOnlyList<TimeSlotItem> Items, int Page, int PageSize, int TotalCount, int TotalPages,
    TimeSlotSummary Summary);
public sealed record TimeSlotPreviewItem(
    DateOnly Date, TimeOnly Start, TimeOnly End, string Status);
public sealed record TimeSlotPreviewResponse(
    Guid DoctorScheduleId, string DoctorName, string RoomName, DateOnly From, DateOnly To,
    int DurationMinutes, int Capacity, int NewCount, int ExistingCount, int ConflictCount,
    int PastCount, int RemainderMinutes, int TotalNewCapacity, IReadOnlyList<TimeSlotPreviewItem> Items);
public sealed record TimeSlotGenerationResult(int Created, int SkippedExisting, int SkippedPast, int RemainderMinutes);

public sealed record TimeSlotGenerationRequest(
    Guid DoctorScheduleId, DateOnly From, DateOnly To, int DurationMinutes = 30, int Capacity = 1)
    : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (DoctorScheduleId == Guid.Empty) yield return new("Chọn lịch làm việc.", [nameof(DoctorScheduleId)]);
        if (From.Year < 2000 || To == DateOnly.MaxValue || To < From || To.DayNumber - From.DayNumber >= 30)
            yield return new("Khoảng sinh lịch tối đa 30 ngày.", [nameof(From), nameof(To)]);
        if (DurationMinutes is not (15 or 20 or 30 or 45 or 60))
            yield return new("Thời lượng không được hỗ trợ.", [nameof(DurationMinutes)]);
        if (Capacity <= 0 || Capacity > 100)
            yield return new("Sức chứa phải từ 1 đến 100.", [nameof(Capacity)]);
    }
}

public sealed record UpdateTimeSlotCapacityRequest(int Capacity, string RowVersion)
    : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (Capacity <= 0 || Capacity > 100) yield return new("Sức chứa phải từ 1 đến 100.", [nameof(Capacity)]);
        if (!ValidVersion(RowVersion)) yield return new("Phiên bản dữ liệu không hợp lệ.", [nameof(RowVersion)]);
    }

    private static bool ValidVersion(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        try { return Convert.FromBase64String(value).Length == 8; }
        catch (FormatException) { return false; }
    }
}
