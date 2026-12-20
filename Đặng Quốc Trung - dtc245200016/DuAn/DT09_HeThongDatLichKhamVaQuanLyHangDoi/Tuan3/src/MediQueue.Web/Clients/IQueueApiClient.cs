using MediQueue.Contracts.Queues;

namespace MediQueue.Web.Clients;

public interface IQueueApiClient
{
    Task<ApiClientResult<IReadOnlyList<QueueDoctorOptionDto>>> DoctorsAsync(string token, CancellationToken ct);
    Task<ApiClientResult<QueueSummaryDto>> GetAsync(string token, Guid doctorId,
        DateOnly? date, Guid? appointmentId, CancellationToken ct);
}
