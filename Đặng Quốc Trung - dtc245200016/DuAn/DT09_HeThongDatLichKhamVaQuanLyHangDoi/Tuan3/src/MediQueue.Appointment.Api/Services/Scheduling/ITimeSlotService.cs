using System.Security.Claims;
using MediQueue.Contracts.Scheduling;
using MediQueue.Appointment.Api.Services;

namespace MediQueue.Appointment.Api.Services.Scheduling;

public interface ITimeSlotService
{
    Task<AccountServiceResult<PagedTimeSlots>> ListAsync(TimeSlotQuery query, CancellationToken ct);
    Task<AccountServiceResult<PagedTimeSlots>> MineAsync(ClaimsPrincipal user, TimeSlotQuery query, CancellationToken ct);
    Task<AccountServiceResult<TimeSlotItem>> GetAsync(Guid id, CancellationToken ct);
    Task<AccountServiceResult<TimeSlotOptions>> OptionsAsync(CancellationToken ct);
    Task<AccountServiceResult<TimeSlotPreviewResponse>> PreviewAsync(TimeSlotGenerationRequest request, CancellationToken ct);
    Task<AccountServiceResult<TimeSlotGenerationResult>> GenerateAsync(ClaimsPrincipal user, TimeSlotGenerationRequest request, CancellationToken ct);
    Task<AccountServiceResult<TimeSlotItem>> UpdateCapacityAsync(ClaimsPrincipal user, Guid id, UpdateTimeSlotCapacityRequest request, CancellationToken ct);
    Task<AccountServiceResult> SetOpenAsync(ClaimsPrincipal user, Guid id, bool open, CancellationToken ct);
}
