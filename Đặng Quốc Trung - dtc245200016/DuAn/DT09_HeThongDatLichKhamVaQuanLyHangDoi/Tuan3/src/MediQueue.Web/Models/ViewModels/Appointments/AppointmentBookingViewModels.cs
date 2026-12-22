using MediQueue.Contracts.Appointments;
using MediQueue.Contracts.Queues;

namespace MediQueue.Web.Models.ViewModels.Appointments;

public sealed class AppointmentConfirmationViewModel
{
    public Guid TimeSlotId { get; set; }
    public Guid? DoctorId { get; set; }
    public DateOnly? AppointmentDate { get; set; }
    public Guid IdempotencyKey { get; set; }
    public AppointmentBookingPreview? Preview { get; set; }
    public string? ErrorMessage { get; set; }
}

public sealed record AppointmentSuccessViewModel(AppointmentBookingResponse Appointment,
    QueueSummaryDto? Queue = null, string? QueueError = null);

public sealed record AppointmentListViewModel(AppointmentPage Page, AppointmentQuery Query,
    IReadOnlyList<QueueDoctorOptionDto>? Doctors = null, bool DoctorOptionsUnavailable = false);
