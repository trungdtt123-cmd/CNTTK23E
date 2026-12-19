using MediQueue.Contracts.Scheduling;

namespace MediQueue.Web.Clients;

public interface ITimeSlotsApiClient
{
    Task<ApiClientResult<PagedTimeSlots>> ListAsync(string token, TimeSlotQuery query, bool mine, CancellationToken ct);
    Task<ApiClientResult<TimeSlotItem>> GetAsync(string token, Guid id, CancellationToken ct);
    Task<ApiClientResult<TimeSlotOptions>> OptionsAsync(string token, CancellationToken ct);
    Task<ApiClientResult<TimeSlotPreviewResponse>> PreviewAsync(string token, TimeSlotGenerationRequest request, CancellationToken ct);
    Task<ApiClientResult<TimeSlotGenerationResult>> GenerateAsync(string token, TimeSlotGenerationRequest request, CancellationToken ct);
    Task<ApiClientResult<TimeSlotItem>> UpdateCapacityAsync(string token, Guid id, UpdateTimeSlotCapacityRequest request, CancellationToken ct);
    Task<ApiClientResult> SetOpenAsync(string token, Guid id, bool open, CancellationToken ct);
}
