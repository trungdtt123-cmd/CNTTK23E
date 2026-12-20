using MediQueue.Contracts.Appointments;

namespace MediQueue.Web.Models.ViewModels.Appointments;

public sealed class AppointmentConfirmationViewModel
{
    public Guid TimeSlotId { get; set; }
    public Guid IdempotencyKey { get; set; }
    public AppointmentBookingPreview? Preview { get; set; }
    public string? ErrorMessage { get; set; }
}

public sealed record AppointmentSuccessViewModel(AppointmentBookingResponse Appointment);

public sealed record AppointmentListViewModel(AppointmentPage Page, AppointmentQuery Query);
