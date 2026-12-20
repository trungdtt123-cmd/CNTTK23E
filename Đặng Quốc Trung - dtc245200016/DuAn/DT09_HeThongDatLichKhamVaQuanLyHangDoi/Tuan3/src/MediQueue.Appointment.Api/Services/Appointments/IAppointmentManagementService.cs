using System.Security.Claims;
using MediQueue.Contracts.Appointments;
using MediQueue.Appointment.Api.Services;

namespace MediQueue.Appointment.Api.Services.Appointments;

public interface IAppointmentManagementService
{
    Task<AccountServiceResult<AppointmentPage>> ListAsync(ClaimsPrincipal user, AppointmentQuery query, CancellationToken ct);
    Task<AccountServiceResult<AppointmentBookingResponse>> GetAsync(ClaimsPrincipal user, Guid id, CancellationToken ct);
    Task<AccountServiceResult<AppointmentCancelled>> CancelAsync(ClaimsPrincipal user, Guid id, CancellationToken ct);
}
