using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MediQueue.Contracts.Scheduling;

namespace MediQueue.Web.Clients;

public sealed class TimeSlotsApiClient(HttpClient http) : ITimeSlotsApiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    public Task<ApiClientResult<PagedTimeSlots>> ListAsync(string token, TimeSlotQuery q, bool mine, CancellationToken ct)
    {
        string path = mine ? "api/time-slots/me" : "api/time-slots";
        string url = $"{path}?search={Uri.EscapeDataString(q.Search ?? "")}&doctorId={q.DoctorId}&departmentId={q.DepartmentId}&roomId={q.RoomId}&from={q.From:yyyy-MM-dd}&to={q.To:yyyy-MM-dd}&status={q.Status}&availability={q.Availability}&sortBy={q.SortBy}&sortDirection={q.SortDirection}&page={q.Page}&pageSize={q.PageSize}";
        return SendAsync<PagedTimeSlots>(HttpMethod.Get, url, token, null, ct);
    }
    public Task<ApiClientResult<TimeSlotItem>> GetAsync(string token, Guid id, CancellationToken ct) =>
        SendAsync<TimeSlotItem>(HttpMethod.Get, $"api/time-slots/{id}", token, null, ct);
    public Task<ApiClientResult<TimeSlotOptions>> OptionsAsync(string token, CancellationToken ct) =>
        SendAsync<TimeSlotOptions>(HttpMethod.Get, "api/time-slots/options", token, null, ct);
    public Task<ApiClientResult<TimeSlotPreviewResponse>> PreviewAsync(string token, TimeSlotGenerationRequest request, CancellationToken ct) =>
        SendAsync<TimeSlotPreviewResponse>(HttpMethod.Post, "api/time-slots/preview", token, request, ct);
    public Task<ApiClientResult<TimeSlotGenerationResult>> GenerateAsync(string token, TimeSlotGenerationRequest request, CancellationToken ct) =>
        SendAsync<TimeSlotGenerationResult>(HttpMethod.Post, "api/time-slots/generate", token, request, ct);
    public Task<ApiClientResult<TimeSlotItem>> UpdateCapacityAsync(string token, Guid id, UpdateTimeSlotCapacityRequest request, CancellationToken ct) =>
        SendAsync<TimeSlotItem>(HttpMethod.Put, $"api/time-slots/{id}/capacity", token, request, ct);
    public async Task<ApiClientResult> SetOpenAsync(string token, Guid id, bool open, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"api/time-slots/{id}/{(open ? "open" : "close")}");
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
