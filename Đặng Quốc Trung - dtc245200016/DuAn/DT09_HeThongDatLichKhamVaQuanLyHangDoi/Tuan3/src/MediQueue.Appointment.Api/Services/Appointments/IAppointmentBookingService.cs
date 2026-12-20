using System.Security.Claims;
using MediQueue.Contracts.Appointments;
using MediQueue.Appointment.Api.Services;

namespace MediQueue.Appointment.Api.Services.Appointments;

public interface IAppointmentBookingService
{
    Task<AccountServiceResult<AppointmentBookingPreview>> PreviewAsync(ClaimsPrincipal user, Guid slotId, CancellationToken ct);
    Task<AccountServiceResult<AppointmentBookingResponse>> BookAsync(ClaimsPrincipal user, CreateAppointmentRequest request, Guid key, CancellationToken ct);
    Task<AccountServiceResult<AppointmentBookingResponse>> GetAsync(ClaimsPrincipal user, Guid id, CancellationToken ct);
}
