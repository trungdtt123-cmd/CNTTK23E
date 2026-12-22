using MediQueue.Contracts.Dashboard;
using MediQueue.Web.Clients;
using System.Net;

namespace MediQueue.IntegrationTests.Web;

public sealed class FakeDashboardApiClient : IDashboardApiClient
{
    public bool SummaryUnavailable { get; set; }
    public bool ActivityUnavailable { get; set; }
    public int AppointmentBadge { get; set; }
    public int QueueBadge { get; set; }
    public DoctorDailyActivityPage? ActivityOverride { get; set; }
    public OperationalSummary? SummaryOverride { get; set; }
    public DateOnly? LastSummaryDate { get; private set; }
    public DateOnly? LastActivityDate { get; private set; }
    public Task<ApiClientResult<OperationalSummary>> GetOperationalSummaryAsync(string accessToken,
        DateOnly? date, CancellationToken cancellationToken)
    {
        LastSummaryDate = date;
        if (SummaryUnavailable) return Task.FromResult(ApiClientResult<OperationalSummary>.Failure(ApiProblem.Unavailable()));
        string role = accessToken.Split('|').LastOrDefault() ?? "Patient";
        return Task.FromResult(ApiClientResult<OperationalSummary>.Success(SummaryOverride is { } value
            ? value with { ServiceDate = date ?? value.ServiceDate, Role = role }
            : new(role,
            date ?? new DateOnly(2026, 12, 22), DateTimeOffset.UtcNow, AppointmentBadge, QueueBadge, null,
            0, 0, 0, 0, 0, 0, 0, 0, 0)));
    }

    public Task<ApiClientResult<DoctorDailyActivityPage>> GetDoctorActivityAsync(string accessToken,
        DateOnly date, int page, CancellationToken cancellationToken)
    {
        LastActivityDate = date;
        if (ActivityUnavailable) return Task.FromResult(
            ApiClientResult<DoctorDailyActivityPage>.Failure(ApiProblem.Unavailable()));
        return Task.FromResult(ApiClientResult<DoctorDailyActivityPage>.Success(
            ActivityOverride is { } value ? value with { ServiceDate = date, Page = page } :
                new([], 0, page, 12, date)));
    }

    public Task<ApiClientResult<DashboardResponse>> GetDashboardAsync(
        string accessToken,
        CancellationToken cancellationToken)
    {
        string[] tokenParts = accessToken.Split('|');
        string scenario = tokenParts.Length >= 3 ? tokenParts[^2] : string.Empty;
        string role = tokenParts.LastOrDefault() ?? "Patient";
        if (scenario == "dashboard401")
        {
            return Task.FromResult(ApiClientResult<DashboardResponse>.Failure(new ApiProblem(
                HttpStatusCode.Unauthorized, "Phiên không hợp lệ", "Vui lòng đăng nhập lại.",
                new Dictionary<string, string[]>())));
        }
        if (scenario == "dashboard403")
        {
            return Task.FromResult(ApiClientResult<DashboardResponse>.Failure(new ApiProblem(
                HttpStatusCode.Forbidden, "Không có quyền", "Tài khoản không có quyền truy cập.",
                new Dictionary<string, string[]>())));
        }
        if (scenario == "dashboardunavailable")
        {
            return Task.FromResult(ApiClientResult<DashboardResponse>.Failure(ApiProblem.Unavailable()));
        }
        if (scenario == "dashboard500")
        {
            return Task.FromResult(ApiClientResult<DashboardResponse>.Failure(new ApiProblem(
                HttpStatusCode.InternalServerError,
                "An error occurred while processing your request.",
                "Internal exception details must stay on the server.",
                new Dictionary<string, string[]>())));
        }
        DashboardAccountSummary account = new(
            $"Tài khoản {role}",
            $"{role.ToLowerInvariant()}@mediqueue.test",
            "0901234567",
            true);
        DashboardResponse response = role switch
        {
            "Admin" => new(role, account, new AdminDashboardResponse(
                new DashboardCountSummary(4, 4),
                new DashboardCountSummary(1, 1),
                new DashboardCountSummary(1, 1),
                new DashboardCountSummary(2, 2),
                new DashboardCountSummary(3, 2),
                [new("Admin", 1), new("Doctor", 1), new("Receptionist", 1), new("Patient", 1)]), null, null, null),
            "Doctor" => new(role, account, null, new DoctorDashboardResponse(
                true, Guid.NewGuid(), "Bác sĩ An", "TIM", "Tim mạch", true), null, null),
            "Receptionist" => new(role, account, null, null, new ReceptionistDashboardResponse(
                new DashboardCountSummary(1, 1),
                new DashboardCountSummary(1, 1),
                new DashboardCountSummary(2, 2),
                new DashboardCountSummary(3, 2)), null),
            _ => new("Patient", account, null, null, null, new PatientDashboardResponse(
                true, Guid.NewGuid(), "Nguyễn An", new DateOnly(1998, 5, 20), true))
        };
        return Task.FromResult(ApiClientResult<DashboardResponse>.Success(response));
    }
}
