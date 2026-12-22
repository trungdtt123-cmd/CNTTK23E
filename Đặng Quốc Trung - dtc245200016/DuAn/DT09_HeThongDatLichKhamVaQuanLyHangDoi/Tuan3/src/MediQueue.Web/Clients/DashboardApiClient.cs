using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MediQueue.Contracts.Dashboard;

namespace MediQueue.Web.Clients;

public sealed class DashboardApiClient(HttpClient httpClient) : IDashboardApiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<ApiClientResult<OperationalSummary>> GetOperationalSummaryAsync(string accessToken,
        DateOnly? date, CancellationToken cancellationToken)
    {
        try
        {
            string route = "api/dashboard/operational-summary" + (date.HasValue ? $"?date={date:yyyy-MM-dd}" : "");
            using var request = new HttpRequestMessage(HttpMethod.Get, route);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            using HttpResponseMessage response = await httpClient.SendAsync(request,
                HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return ApiClientResult<OperationalSummary>.Failure(await ApiProblemReader.ReadAsync(response, cancellationToken));
            OperationalSummary? value = await response.Content.ReadFromJsonAsync<OperationalSummary>(JsonOptions, cancellationToken);
            return value is null ? ApiClientResult<OperationalSummary>.Failure(ApiProblem.InvalidResponse()) :
                ApiClientResult<OperationalSummary>.Success(value);
        }
        catch (Exception ex) when ((ex is HttpRequestException or TaskCanceledException) && !cancellationToken.IsCancellationRequested)
        { return ApiClientResult<OperationalSummary>.Failure(ApiProblem.Unavailable()); }
        catch (JsonException) { return ApiClientResult<OperationalSummary>.Failure(ApiProblem.InvalidResponse()); }
    }

    public async Task<ApiClientResult<DoctorDailyActivityPage>> GetDoctorActivityAsync(string accessToken,
        DateOnly date, int page, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get,
                $"api/dashboard/doctor-activity?date={date:yyyy-MM-dd}&page={page}");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            using HttpResponseMessage response = await httpClient.SendAsync(request,
                HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return ApiClientResult<DoctorDailyActivityPage>.Failure(
                    await ApiProblemReader.ReadAsync(response, cancellationToken));
            DoctorDailyActivityPage? value = await response.Content.ReadFromJsonAsync<DoctorDailyActivityPage>(
                JsonOptions, cancellationToken);
            return value is null ? ApiClientResult<DoctorDailyActivityPage>.Failure(ApiProblem.InvalidResponse()) :
                ApiClientResult<DoctorDailyActivityPage>.Success(value);
        }
        catch (Exception ex) when ((ex is HttpRequestException or TaskCanceledException) && !cancellationToken.IsCancellationRequested)
        { return ApiClientResult<DoctorDailyActivityPage>.Failure(ApiProblem.Unavailable()); }
        catch (JsonException) { return ApiClientResult<DoctorDailyActivityPage>.Failure(ApiProblem.InvalidResponse()); }
    }

    public async Task<ApiClientResult<DashboardResponse>> GetDashboardAsync(
        string accessToken,
        CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "api/dashboard/me");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            using HttpResponseMessage response = await httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                return ApiClientResult<DashboardResponse>.Failure(
                    await ApiProblemReader.ReadAsync(response, cancellationToken));
            }

            DashboardResponse? value = await response.Content.ReadFromJsonAsync<DashboardResponse>(
                JsonOptions,
                cancellationToken);
            return value is null
                ? InvalidResponse("Dịch vụ trả về Dashboard không đầy đủ.")
                : ApiClientResult<DashboardResponse>.Success(value);
        }
        catch (Exception exception) when (
            exception is HttpRequestException or TaskCanceledException &&
            !cancellationToken.IsCancellationRequested)
        {
            return ApiClientResult<DashboardResponse>.Failure(ApiProblem.Unavailable());
        }
        catch (JsonException)
        {
            return InvalidResponse("Dịch vụ trả về Dashboard không thể đọc được.");
        }
    }

    private static ApiClientResult<DashboardResponse> InvalidResponse(string detail) =>
        ApiClientResult<DashboardResponse>.Failure(new ApiProblem(
            HttpStatusCode.BadGateway,
            "Phản hồi không hợp lệ",
            detail,
            new Dictionary<string, string[]>()));
}
