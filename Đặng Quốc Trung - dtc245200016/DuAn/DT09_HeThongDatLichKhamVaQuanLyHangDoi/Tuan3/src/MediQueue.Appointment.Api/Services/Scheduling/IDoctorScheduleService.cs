using System.Security.Claims;
using MediQueue.Contracts.Scheduling;
using MediQueue.Appointment.Api.Services;

namespace MediQueue.Appointment.Api.Services.Scheduling;

public interface IDoctorScheduleService
{
    Task<AccountServiceResult<PagedDoctorSchedules>> ListAsync(DoctorScheduleQuery query, CancellationToken ct);
    Task<AccountServiceResult<PagedDoctorSchedules>> MineAsync(ClaimsPrincipal user, DoctorScheduleQuery query, CancellationToken ct);
    Task<AccountServiceResult<DoctorScheduleItem>> GetAsync(Guid id, CancellationToken ct);
    Task<AccountServiceResult<DoctorScheduleOptions>> OptionsAsync(CancellationToken ct);
    Task<AccountServiceResult<DoctorScheduleItem>> CreateAsync(ClaimsPrincipal user, SaveDoctorScheduleRequest request, CancellationToken ct);
    Task<AccountServiceResult<DoctorScheduleItem>> UpdateAsync(ClaimsPrincipal user, Guid id, SaveDoctorScheduleRequest request, CancellationToken ct);
    Task<AccountServiceResult> SetActiveAsync(ClaimsPrincipal user, Guid id, bool active, CancellationToken ct);
}
