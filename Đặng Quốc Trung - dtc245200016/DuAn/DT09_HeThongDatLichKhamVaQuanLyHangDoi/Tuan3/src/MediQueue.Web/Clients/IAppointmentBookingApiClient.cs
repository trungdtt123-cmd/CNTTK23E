using MediQueue.Contracts.Appointments;

namespace MediQueue.Web.Clients;

public interface IAppointmentBookingApiClient
{
    Task<ApiClientResult<AppointmentBookingPreview>> PreviewAsync(string token, Guid slotId, CancellationToken ct);
    Task<ApiClientResult<AppointmentBookingResponse>> BookAsync(string token, Guid slotId, Guid key, CancellationToken ct);
    Task<ApiClientResult<AppointmentBookingResponse>> GetAsync(string token, Guid appointmentId, CancellationToken ct);
    Task<ApiClientResult<AppointmentPage>> ListAsync(string token, AppointmentQuery query, CancellationToken ct);
    Task<ApiClientResult> CancelAsync(string token, Guid appointmentId, CancellationToken ct);
}
