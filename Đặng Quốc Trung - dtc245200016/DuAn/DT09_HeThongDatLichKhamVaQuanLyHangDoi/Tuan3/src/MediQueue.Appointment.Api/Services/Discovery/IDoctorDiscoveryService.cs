using MediQueue.Appointment.Api.Services;
using MediQueue.Contracts.Discovery;

namespace MediQueue.Appointment.Api.Services.Discovery;

public interface IDoctorDiscoveryService
{
    Task<AccountServiceResult<DoctorDiscoveryPage>> SearchAsync(DoctorDiscoveryQuery query, CancellationToken ct);
    Task<AccountServiceResult<DoctorAvailableSlotsPage>> SlotsAsync(Guid doctorId, AvailableSlotsQuery query, CancellationToken ct);
}
