using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MediQueue.Contracts.Discovery;

namespace MediQueue.Web.Clients;

public sealed class DoctorDiscoveryApiClient(HttpClient http) : IDoctorDiscoveryApiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    public Task<ApiClientResult<DoctorDiscoveryPage>> SearchAsync(string? token, DoctorDiscoveryQuery q, CancellationToken ct) =>
        GetAsync<DoctorDiscoveryPage>(
            $"doctors?keyword={Uri.EscapeDataString(q.Keyword ?? "")}&departmentId={q.DepartmentId}&roomId={q.RoomId}&date={q.Date:yyyy-MM-dd}&hasAvailability={q.HasAvailability}&page={q.Page}&pageSize={q.PageSize}",
            token, ct);

    public Task<ApiClientResult<DoctorAvailableSlotsPage>> SlotsAsync(string? token, Guid id, AvailableSlotsQuery q, CancellationToken ct) =>
        GetAsync<DoctorAvailableSlotsPage>(
            $"doctors/{id}/slots?date={q.Date:yyyy-MM-dd}&fromDate={q.FromDate:yyyy-MM-dd}&toDate={q.ToDate:yyyy-MM-dd}&roomId={q.RoomId}&includeUnavailable={q.IncludeUnavailable}&page={q.Page}&pageSize={q.PageSize}",
            token, ct);

    private async Task<ApiClientResult<T>> GetAsync<T>(string url, string? token, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (!string.IsNullOrWhiteSpace(token))
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using HttpResponseMessage response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode) return ApiClientResult<T>.Failure(await ApiProblemReader.ReadAsync(response, ct));
            T? value = await response.Content.ReadFromJsonAsync<T>(JsonOptions, ct);
            return value is null ? ApiClientResult<T>.Failure(ApiProblem.InvalidResponse()) : ApiClientResult<T>.Success(value);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        { return ApiClientResult<T>.Failure(ApiProblem.Unavailable()); }
        catch (JsonException) { return ApiClientResult<T>.Failure(ApiProblem.InvalidResponse()); }
    }
}
