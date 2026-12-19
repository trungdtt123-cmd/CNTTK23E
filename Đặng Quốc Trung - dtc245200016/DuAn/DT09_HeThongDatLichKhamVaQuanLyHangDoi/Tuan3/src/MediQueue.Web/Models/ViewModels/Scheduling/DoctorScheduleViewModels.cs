using System.ComponentModel.DataAnnotations;
using MediQueue.Contracts.Scheduling;

namespace MediQueue.Web.Models.ViewModels.Scheduling;

public sealed record DoctorSchedulesIndexViewModel(DoctorScheduleQuery Query, PagedDoctorSchedules Results, DoctorScheduleOptions Options, bool IsAdmin, bool IsMine);
public sealed class DoctorScheduleFormViewModel
{
    public Guid Id { get; set; }
    [Required(ErrorMessage = "Chọn bác sĩ."), Display(Name = "Bác sĩ")]
    public Guid DoctorId { get; set; }
    [Required(ErrorMessage = "Chọn phòng khám."), Display(Name = "Phòng khám")]
    public Guid RoomId { get; set; }
    [Display(Name = "Thứ trong tuần")]
    public DayOfWeek DayOfWeek { get; set; }
    [Required, Display(Name = "Giờ bắt đầu")]
    public TimeOnly StartTime { get; set; }
    [Required, Display(Name = "Giờ kết thúc")]
    public TimeOnly EndTime { get; set; }
    public DoctorScheduleOptions Options { get; set; } = new([], [], []);
}
