using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MediQueue.Contracts.Scheduling;

namespace MediQueue.Web.Clients;

public sealed class DoctorSchedulesApiClient(HttpClient http) : IDoctorSchedulesApiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    public Task<ApiClientResult<PagedDoctorSchedules>> ListAsync(string token, DoctorScheduleQuery q, bool mine, CancellationToken ct)
    {
        string path = mine ? "api/doctor-schedules/me" : "api/doctor-schedules";
        string url = $"{path}?search={Uri.EscapeDataString(q.Search ?? "")}&departmentId={q.DepartmentId}&doctorId={q.DoctorId}&roomId={q.RoomId}&dayOfWeek={q.DayOfWeek}&status={q.Status}&sortBy={q.SortBy}&sortDirection={q.SortDirection}&page={q.Page}&pageSize={q.PageSize}";
        return SendAsync<PagedDoctorSchedules>(HttpMethod.Get, url, token, null, ct);
    }
    public Task<ApiClientResult<DoctorScheduleItem>> GetAsync(string token, Guid id, CancellationToken ct) =>
        SendAsync<DoctorScheduleItem>(HttpMethod.Get, $"api/doctor-schedules/{id}", token, null, ct);
    public Task<ApiClientResult<DoctorScheduleOptions>> OptionsAsync(string token, CancellationToken ct) =>
        SendAsync<DoctorScheduleOptions>(HttpMethod.Get, "api/doctor-schedules/options", token, null, ct);
    public Task<ApiClientResult<DoctorScheduleItem>> CreateAsync(string token, SaveDoctorScheduleRequest request, CancellationToken ct) =>
        SendAsync<DoctorScheduleItem>(HttpMethod.Post, "api/doctor-schedules", token, request, ct);
    public Task<ApiClientResult<DoctorScheduleItem>> UpdateAsync(string token, Guid id, SaveDoctorScheduleRequest request, CancellationToken ct) =>
        SendAsync<DoctorScheduleItem>(HttpMethod.Put, $"api/doctor-schedules/{id}", token, request, ct);
    public async Task<ApiClientResult> SetActiveAsync(string token, Guid id, bool active, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"api/doctor-schedules/{id}/{(active ? "activate" : "deactivate")}");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using HttpResponseMessage response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            return response.IsSuccessStatusCode ? ApiClientResult.Success() : ApiClientResult.Failure(await ApiProblemReader.ReadAsync(response, ct));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested) { return ApiClientResult.Failure(ApiProblem.Unavailable()); }
    }
    private async Task<ApiClientResult<T>> SendAsync<T>(HttpMethod method, string url, string token, object? body, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(method, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (body is not null) request.Content = JsonContent.Create(body);
            using HttpResponseMessage response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode) return ApiClientResult<T>.Failure(await ApiProblemReader.ReadAsync(response, ct));
            T? value = await response.Content.ReadFromJsonAsync<T>(JsonOptions, ct);
            return value is null ? ApiClientResult<T>.Failure(ApiProblem.InvalidResponse()) : ApiClientResult<T>.Success(value);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested) { return ApiClientResult<T>.Failure(ApiProblem.Unavailable()); }
        catch (JsonException) { return ApiClientResult<T>.Failure(ApiProblem.InvalidResponse()); }
    }
}
