using System.ComponentModel.DataAnnotations;
using MediQueue.Contracts.Scheduling;

namespace MediQueue.Web.Models.ViewModels.Scheduling;

public sealed record TimeSlotsIndexViewModel(TimeSlotQuery Query, PagedTimeSlots Results, TimeSlotOptions Options, bool IsAdmin, bool IsMine);

public sealed class GenerateTimeSlotsViewModel
{
    [Required(ErrorMessage = "Chọn lịch làm việc."), Display(Name = "Lịch làm việc")]
    public Guid DoctorScheduleId { get; set; }
    [Required, Display(Name = "Từ ngày")]
    public DateOnly From { get; set; } = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).DateTime);
    [Required, Display(Name = "Đến ngày")]
    public DateOnly To { get; set; } = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).DateTime);
    [Display(Name = "Thời lượng (phút)")]
    public int DurationMinutes { get; set; } = 30;
    [Range(1, 100, ErrorMessage = "Sức chứa phải từ 1 đến 100."), Display(Name = "Sức chứa mỗi khung giờ")]
    public int Capacity { get; set; } = 1;
    public TimeSlotOptions Options { get; set; } = new([], [], [], []);
    public TimeSlotPreviewResponse? Preview { get; set; }
}

public sealed class EditTimeSlotCapacityViewModel
{
    public Guid Id { get; set; }
    public string DoctorName { get; set; } = string.Empty;
    public DateTimeOffset StartAtUtc { get; set; }
    public int BookedCount { get; set; }
    [Range(1, 100, ErrorMessage = "Sức chứa phải từ 1 đến 100."), Display(Name = "Sức chứa")]
    public int Capacity { get; set; }
    public string RowVersion { get; set; } = string.Empty;
}
