using MediQueue.Contracts.Discovery;

namespace MediQueue.Web.Clients;

public interface IDoctorDiscoveryApiClient
{
    Task<ApiClientResult<DoctorDiscoveryPage>> SearchAsync(string? token, DoctorDiscoveryQuery query, CancellationToken ct);
    Task<ApiClientResult<DoctorAvailableSlotsPage>> SlotsAsync(string? token, Guid doctorId, AvailableSlotsQuery query, CancellationToken ct);
}
