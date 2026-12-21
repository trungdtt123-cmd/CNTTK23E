using System.Security.Claims;
using MediQueue.Appointment.Api.Services;
using MediQueue.Contracts.Queues;

namespace MediQueue.Appointment.Api.Services.Queues;

public interface IQueueCommandService
{
    Task<AccountServiceResult<CheckInResponse>> CheckInAsync(ClaimsPrincipal user, Guid appointmentId,
        CancellationToken ct);
    Task<AccountServiceResult<QueueCommandResponse>> CallNextAsync(ClaimsPrincipal user, Guid doctorId,
        Guid idempotencyKey, CancellationToken ct);
    Task<AccountServiceResult<QueueCommandResponse>> CompleteAsync(ClaimsPrincipal user,
        Guid ticketId, CancellationToken ct);
    Task<AccountServiceResult<QueueCommandResponse>> NoShowAsync(ClaimsPrincipal user,
        Guid ticketId, CancellationToken ct);
}
