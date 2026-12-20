using System.Security.Claims;
using MediQueue.Appointment.Api.Services;
using MediQueue.Contracts.Queues;

namespace MediQueue.Appointment.Api.Services.Queues;

public interface IQueueQueryService
{
    Task<AccountServiceResult<IReadOnlyList<QueueDoctorOptionDto>>> GetDoctorsAsync(ClaimsPrincipal user,
        CancellationToken ct);
    Task<AccountServiceResult<QueueSummaryDto>> GetAsync(ClaimsPrincipal user, Guid doctorId,
        DateOnly? date, Guid? appointmentId, CancellationToken ct);
}
