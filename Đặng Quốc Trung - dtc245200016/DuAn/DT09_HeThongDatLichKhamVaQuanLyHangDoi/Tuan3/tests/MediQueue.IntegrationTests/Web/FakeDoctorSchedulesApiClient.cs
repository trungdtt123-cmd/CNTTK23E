using MediQueue.Contracts.Scheduling;
using MediQueue.Web.Clients;

namespace MediQueue.IntegrationTests.Web;

public sealed class FakeDoctorSchedulesApiClient : IDoctorSchedulesApiClient
{
    private static readonly Guid Id = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static DoctorScheduleItem Item => new(Id, Guid.NewGuid(), "Bác sĩ A", Guid.NewGuid(), "Nội khoa",
        Guid.NewGuid(), "P101", "Phòng 101", DayOfWeek.Monday, new(8, 0), new(9, 0), true, 0);
    public Task<ApiClientResult<PagedDoctorSchedules>> ListAsync(string token, DoctorScheduleQuery q, bool mine, CancellationToken ct) =>
        Task.FromResult(ApiClientResult<PagedDoctorSchedules>.Success(new([Item], 1, 10, 1, 1, new(1, 1, 0))));
    public Task<ApiClientResult<DoctorScheduleItem>> GetAsync(string token, Guid id, CancellationToken ct) =>
        Task.FromResult(ApiClientResult<DoctorScheduleItem>.Success(Item));
    public Task<ApiClientResult<DoctorScheduleOptions>> OptionsAsync(string token, CancellationToken ct) =>
        Task.FromResult(ApiClientResult<DoctorScheduleOptions>.Success(new(
            [new(Item.DoctorId, Item.DoctorName)], [new(Item.RoomId, Item.RoomCode)], [new(Item.DepartmentId, Item.DepartmentName)])));
    public Task<ApiClientResult<DoctorScheduleItem>> CreateAsync(string token, SaveDoctorScheduleRequest request, CancellationToken ct) =>
        Task.FromResult(ApiClientResult<DoctorScheduleItem>.Success(Item));
    public Task<ApiClientResult<DoctorScheduleItem>> UpdateAsync(string token, Guid id, SaveDoctorScheduleRequest request, CancellationToken ct) =>
        Task.FromResult(ApiClientResult<DoctorScheduleItem>.Success(Item));
    public Task<ApiClientResult> SetActiveAsync(string token, Guid id, bool active, CancellationToken ct) =>
        Task.FromResult(ApiClientResult.Success());
}
