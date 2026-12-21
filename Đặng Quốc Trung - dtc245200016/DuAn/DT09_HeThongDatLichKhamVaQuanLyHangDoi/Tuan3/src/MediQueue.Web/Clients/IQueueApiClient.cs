using MediQueue.Contracts.Queues;

namespace MediQueue.Web.Clients;

public interface IQueueApiClient
{
    Task<ApiClientResult<IReadOnlyList<QueueDoctorOptionDto>>> DoctorsAsync(string token, CancellationToken ct);
    Task<ApiClientResult<QueueSummaryDto>> GetAsync(string token, Guid doctorId,
        DateOnly? date, Guid? appointmentId, CancellationToken ct);
    Task<ApiClientResult<CheckInResponse>> CheckInAsync(string token, Guid appointmentId, CancellationToken ct);
    Task<ApiClientResult<QueueCommandResponse>> CallNextAsync(string token, Guid doctorId,
        Guid idempotencyKey, CancellationToken ct);
    Task<ApiClientResult<QueueCommandResponse>> CompleteAsync(string token, Guid ticketId, CancellationToken ct);
    Task<ApiClientResult<QueueCommandResponse>> NoShowAsync(string token, Guid ticketId, CancellationToken ct);
}
