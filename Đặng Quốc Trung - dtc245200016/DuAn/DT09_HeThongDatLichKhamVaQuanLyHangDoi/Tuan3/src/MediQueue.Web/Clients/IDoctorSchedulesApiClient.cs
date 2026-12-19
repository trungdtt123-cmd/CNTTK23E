using MediQueue.Contracts.Scheduling;

namespace MediQueue.Web.Clients;

public interface IDoctorSchedulesApiClient
{
    Task<ApiClientResult<PagedDoctorSchedules>> ListAsync(string token, DoctorScheduleQuery query, bool mine, CancellationToken ct);
    Task<ApiClientResult<DoctorScheduleItem>> GetAsync(string token, Guid id, CancellationToken ct);
    Task<ApiClientResult<DoctorScheduleOptions>> OptionsAsync(string token, CancellationToken ct);
    Task<ApiClientResult<DoctorScheduleItem>> CreateAsync(string token, SaveDoctorScheduleRequest request, CancellationToken ct);
    Task<ApiClientResult<DoctorScheduleItem>> UpdateAsync(string token, Guid id, SaveDoctorScheduleRequest request, CancellationToken ct);
    Task<ApiClientResult> SetActiveAsync(string token, Guid id, bool active, CancellationToken ct);
}
