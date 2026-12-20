using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MediQueue.Contracts.Appointments;

namespace MediQueue.Web.Clients;

public sealed class AppointmentBookingApiClient(HttpClient http) : IAppointmentBookingApiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public Task<ApiClientResult<AppointmentBookingPreview>> PreviewAsync(string token, Guid slotId, CancellationToken ct) =>
        SendAsync<AppointmentBookingPreview>(HttpMethod.Get, $"appointments/preview/{slotId:D}", token, null, null, ct);

    public Task<ApiClientResult<AppointmentBookingResponse>> BookAsync(string token, Guid slotId, Guid key, CancellationToken ct) =>
        SendAsync<AppointmentBookingResponse>(HttpMethod.Post, "appointments", token, new CreateAppointmentRequest(slotId), key, ct);

    public Task<ApiClientResult<AppointmentBookingResponse>> GetAsync(string token, Guid appointmentId, CancellationToken ct) =>
        SendAsync<AppointmentBookingResponse>(HttpMethod.Get, $"appointments/{appointmentId:D}", token, null, null, ct);

    public Task<ApiClientResult<AppointmentPage>> ListAsync(string token, AppointmentQuery query, CancellationToken ct)
    {
        var fields = new Dictionary<string, string?>
        {
            ["from"] = query.From?.ToString("yyyy-MM-dd"),
            ["to"] = query.To?.ToString("yyyy-MM-dd"),
            ["status"] = query.Status,
            ["doctorId"] = query.DoctorId?.ToString("D"),
            ["departmentId"] = query.DepartmentId?.ToString("D"),
            ["roomId"] = query.RoomId?.ToString("D"),
            ["search"] = query.Search,
            ["page"] = query.Page.ToString(),
            ["pageSize"] = query.PageSize.ToString(),
            ["timeline"] = query.Timeline
        };
        string url = "appointments?" + string.Join("&", fields.Where(x => x.Value is not null)
            .Select(x => $"{Uri.EscapeDataString(x.Key)}={Uri.EscapeDataString(x.Value!)}"));
        return SendAsync<AppointmentPage>(HttpMethod.Get, url, token, null, null, ct);
    }

    public async Task<ApiClientResult> CancelAsync(string token, Guid appointmentId, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Delete, $"appointments/{appointmentId:D}");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using HttpResponseMessage response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            return response.IsSuccessStatusCode ? ApiClientResult.Success() :
                ApiClientResult.Failure(await ApiProblemReader.ReadAsync(response, ct));
        }
        catch (Exception ex) when ((ex is HttpRequestException or TaskCanceledException) && !ct.IsCancellationRequested)
        { return ApiClientResult.Failure(ApiProblem.Unavailable()); }
    }

    private async Task<ApiClientResult<T>> SendAsync<T>(HttpMethod method, string url, string token,
        CreateAppointmentRequest? body, Guid? key, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(method, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (key.HasValue) request.Headers.Add("Idempotency-Key", key.Value.ToString("D"));
            if (body is not null) request.Content = JsonContent.Create(body, options: JsonOptions);
            using HttpResponseMessage response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode) return ApiClientResult<T>.Failure(await ApiProblemReader.ReadAsync(response, ct));
            T? value = await response.Content.ReadFromJsonAsync<T>(JsonOptions, ct);
            return value is null ? ApiClientResult<T>.Failure(ApiProblem.InvalidResponse()) : ApiClientResult<T>.Success(value);
        }
        catch (Exception ex) when ((ex is HttpRequestException or TaskCanceledException) && !ct.IsCancellationRequested)
        { return ApiClientResult<T>.Failure(ApiProblem.Unavailable()); }
        catch (JsonException) { return ApiClientResult<T>.Failure(ApiProblem.InvalidResponse()); }
    }
}
