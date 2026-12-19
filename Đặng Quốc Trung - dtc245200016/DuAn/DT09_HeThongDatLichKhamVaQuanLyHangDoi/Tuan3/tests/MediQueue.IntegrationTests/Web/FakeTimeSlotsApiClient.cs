using MediQueue.Contracts.Scheduling;
using MediQueue.Web.Clients;

namespace MediQueue.IntegrationTests.Web;

public sealed class FakeTimeSlotsApiClient : ITimeSlotsApiClient
{
    private static TimeSlotItem Item => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Bác sĩ A",
        Guid.NewGuid(), "Nội khoa", Guid.NewGuid(), "P101", "Phòng 101",
        new DateTimeOffset(2027, 1, 4, 0, 30, 0, TimeSpan.Zero),
        new DateTimeOffset(2027, 1, 4, 1, 0, 0, TimeSpan.Zero), 3, 1, 2, true,
        Convert.ToBase64String(new byte[8]));
    public Task<ApiClientResult<PagedTimeSlots>> ListAsync(string token, TimeSlotQuery query, bool mine, CancellationToken ct) =>
        Task.FromResult(ApiClientResult<PagedTimeSlots>.Success(new([Item], 1, 10, 1, 1, new(1, 1, 0, 0))));
    public Task<ApiClientResult<TimeSlotItem>> GetAsync(string token, Guid id, CancellationToken ct) =>
        Task.FromResult(ApiClientResult<TimeSlotItem>.Success(Item));
    public Task<ApiClientResult<TimeSlotOptions>> OptionsAsync(string token, CancellationToken ct) =>
        Task.FromResult(ApiClientResult<TimeSlotOptions>.Success(new([], [], [], [])));
    public Task<ApiClientResult<TimeSlotPreviewResponse>> PreviewAsync(string token, TimeSlotGenerationRequest request, CancellationToken ct) =>
        Task.FromResult(ApiClientResult<TimeSlotPreviewResponse>.Success(new(request.DoctorScheduleId, "Bác sĩ A",
            "Phòng 101", request.From, request.To, request.DurationMinutes, request.Capacity,
            request.Capacity == 98 ? 0 : 1, 0, 0, 0, 0, request.Capacity == 98 ? 0 : request.Capacity,
            request.Capacity == 98 ? [] : [new(request.From, new(7, 30), new(8, 0), "new")])));
    public Task<ApiClientResult<TimeSlotGenerationResult>> GenerateAsync(string token, TimeSlotGenerationRequest request, CancellationToken ct) =>
        Task.FromResult(ApiClientResult<TimeSlotGenerationResult>.Success(new(1, 0, 0, 0)));
    public Task<ApiClientResult<TimeSlotItem>> UpdateCapacityAsync(string token, Guid id, UpdateTimeSlotCapacityRequest request, CancellationToken ct) =>
        Task.FromResult(ApiClientResult<TimeSlotItem>.Success(Item));
    public Task<ApiClientResult> SetOpenAsync(string token, Guid id, bool open, CancellationToken ct) =>
        Task.FromResult(ApiClientResult.Success());
}
