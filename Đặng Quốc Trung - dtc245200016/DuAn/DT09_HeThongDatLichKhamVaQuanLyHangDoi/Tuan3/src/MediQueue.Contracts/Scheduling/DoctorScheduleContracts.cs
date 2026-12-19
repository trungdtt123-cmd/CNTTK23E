using System.ComponentModel.DataAnnotations;

namespace MediQueue.Contracts.Scheduling;

public static class DoctorScheduleValues
{
    public static readonly int[] PageSizes = [10, 20, 50];
    public static readonly string[] SortFields = ["day", "doctor", "room", "start", "status"];
}

public sealed record DoctorScheduleQuery(
    string? Search = null, Guid? DepartmentId = null, Guid? DoctorId = null,
    Guid? RoomId = null, DayOfWeek? DayOfWeek = null, string? Status = null,
    string SortBy = "day", string SortDirection = "asc", int Page = 1, int PageSize = 10);

public sealed record DoctorScheduleItem(
    Guid Id, Guid DoctorId, string DoctorName, Guid DepartmentId, string DepartmentName,
    Guid RoomId, string RoomCode, string RoomName, DayOfWeek DayOfWeek,
    TimeOnly StartTime, TimeOnly EndTime, bool IsActive, int TimeSlotCount);
public sealed record DoctorScheduleSummary(int Total, int Active, int Inactive);
public sealed record PagedDoctorSchedules(
    IReadOnlyList<DoctorScheduleItem> Items, int Page, int PageSize, int TotalCount,
    int TotalPages, DoctorScheduleSummary Summary);
public sealed record DoctorScheduleOption(Guid Id, string Label);
public sealed record DoctorScheduleOptions(
    IReadOnlyList<DoctorScheduleOption> Doctors, IReadOnlyList<DoctorScheduleOption> Rooms,
    IReadOnlyList<DoctorScheduleOption> Departments);

public sealed record SaveDoctorScheduleRequest(
    [Required] Guid DoctorId, [Required] Guid RoomId, DayOfWeek DayOfWeek,
    TimeOnly StartTime, TimeOnly EndTime) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (DoctorId == Guid.Empty) yield return new ValidationResult("Chọn bác sĩ.", [nameof(DoctorId)]);
        if (RoomId == Guid.Empty) yield return new ValidationResult("Chọn phòng khám.", [nameof(RoomId)]);
        if (!Enum.IsDefined(DayOfWeek)) yield return new ValidationResult("Thứ trong tuần không hợp lệ.", [nameof(DayOfWeek)]);
        if (EndTime <= StartTime) yield return new ValidationResult("Giờ kết thúc phải sau giờ bắt đầu.", [nameof(EndTime)]);
        if (StartTime.Ticks % TimeSpan.TicksPerSecond != 0 || EndTime.Ticks % TimeSpan.TicksPerSecond != 0)
            yield return new ValidationResult("Giờ làm việc chỉ hỗ trợ độ chính xác đến giây.", [nameof(StartTime), nameof(EndTime)]);
    }
}
