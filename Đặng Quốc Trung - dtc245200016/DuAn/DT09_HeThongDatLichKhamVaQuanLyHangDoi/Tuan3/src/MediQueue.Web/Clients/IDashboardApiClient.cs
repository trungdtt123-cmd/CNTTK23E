using MediQueue.Contracts.Dashboard;

namespace MediQueue.Web.Clients;

public interface IDashboardApiClient
{
    Task<ApiClientResult<DashboardResponse>> GetDashboardAsync(
        string accessToken,
        CancellationToken cancellationToken);
    Task<ApiClientResult<OperationalSummary>> GetOperationalSummaryAsync(
        string accessToken, DateOnly? date, CancellationToken cancellationToken);
    Task<ApiClientResult<DoctorDailyActivityPage>> GetDoctorActivityAsync(
        string accessToken, DateOnly date, int page, CancellationToken cancellationToken);
}
