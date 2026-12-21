using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MediQueue.Contracts.Queues;

namespace MediQueue.Web.Clients;

public sealed class QueueApiClient(HttpClient http) : IQueueApiClient
{
    public Task<ApiClientResult<CheckInResponse>> CheckInAsync(string token, Guid appointmentId,
        CancellationToken ct) => PostAsync<CheckInResponse>(token,
            $"appointments/{appointmentId:D}/check-in", null, ct);

    public Task<ApiClientResult<QueueCommandResponse>> CallNextAsync(string token, Guid doctorId,
        Guid idempotencyKey, CancellationToken ct) => PostAsync<QueueCommandResponse>(token,
            $"queues/{doctorId:D}/call-next", idempotencyKey, ct);

    public Task<ApiClientResult<QueueCommandResponse>> CompleteAsync(string token, Guid ticketId,
        CancellationToken ct) => PostAsync<QueueCommandResponse>(token,
            $"queue-tickets/{ticketId:D}/complete", null, ct);

    public Task<ApiClientResult<QueueCommandResponse>> NoShowAsync(string token, Guid ticketId,
        CancellationToken ct) => PostAsync<QueueCommandResponse>(token,
            $"queue-tickets/{ticketId:D}/no-show", null, ct);

    private async Task<ApiClientResult<T>> PostAsync<T>(string token, string route,
        Guid? idempotencyKey, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, route);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (idempotencyKey.HasValue)
                request.Headers.Add("Idempotency-Key", idempotencyKey.Value.ToString("D"));
            using HttpResponseMessage response = await http.SendAsync(request,
                HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode)
                return ApiClientResult<T>.Failure(await ApiProblemReader.ReadAsync(response, ct));
            T? value = await response.Content.ReadFromJsonAsync<T>(
                new JsonSerializerOptions(JsonSerializerDefaults.Web), ct);
            return value is null ? ApiClientResult<T>.Failure(ApiProblem.InvalidResponse()) :
                ApiClientResult<T>.Success(value);
        }
        catch (Exception ex) when ((ex is HttpRequestException or TaskCanceledException) && !ct.IsCancellationRequested)
        { return ApiClientResult<T>.Failure(ApiProblem.Unavailable()); }
        catch (JsonException) { return ApiClientResult<T>.Failure(ApiProblem.InvalidResponse()); }
    }

    public async Task<ApiClientResult<IReadOnlyList<QueueDoctorOptionDto>>> DoctorsAsync(string token,
        CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "queues/doctors");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using HttpResponseMessage response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode)
                return ApiClientResult<IReadOnlyList<QueueDoctorOptionDto>>.Failure(
                    await ApiProblemReader.ReadAsync(response, ct));
            var doctors = await response.Content.ReadFromJsonAsync<List<QueueDoctorOptionDto>>(
                new JsonSerializerOptions(JsonSerializerDefaults.Web), ct);
            return doctors is null ? ApiClientResult<IReadOnlyList<QueueDoctorOptionDto>>.Failure(
                ApiProblem.InvalidResponse()) : ApiClientResult<IReadOnlyList<QueueDoctorOptionDto>>.Success(doctors);
        }
        catch (Exception ex) when ((ex is HttpRequestException or TaskCanceledException) && !ct.IsCancellationRequested)
        { return ApiClientResult<IReadOnlyList<QueueDoctorOptionDto>>.Failure(ApiProblem.Unavailable()); }
        catch (JsonException) { return ApiClientResult<IReadOnlyList<QueueDoctorOptionDto>>.Failure(ApiProblem.InvalidResponse()); }
    }

    public async Task<ApiClientResult<QueueSummaryDto>> GetAsync(string token, Guid doctorId,
        DateOnly? date, Guid? appointmentId, CancellationToken ct)
    {
        var parameters = new List<string>();
        if (date.HasValue) parameters.Add($"date={date.Value:yyyy-MM-dd}");
        if (appointmentId.HasValue) parameters.Add($"appointmentId={appointmentId.Value:D}");
        string url = $"queues/{doctorId:D}" + (parameters.Count == 0 ? "" : "?" + string.Join("&", parameters));
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using HttpResponseMessage response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode)
                return ApiClientResult<QueueSummaryDto>.Failure(await ApiProblemReader.ReadAsync(response, ct));
            QueueSummaryDto? summary = await response.Content.ReadFromJsonAsync<QueueSummaryDto>(
                new JsonSerializerOptions(JsonSerializerDefaults.Web), ct);
            return summary is null ? ApiClientResult<QueueSummaryDto>.Failure(ApiProblem.InvalidResponse()) :
                ApiClientResult<QueueSummaryDto>.Success(summary);
        }
        catch (Exception ex) when ((ex is HttpRequestException or TaskCanceledException) && !ct.IsCancellationRequested)
        { return ApiClientResult<QueueSummaryDto>.Failure(ApiProblem.Unavailable()); }
        catch (JsonException) { return ApiClientResult<QueueSummaryDto>.Failure(ApiProblem.InvalidResponse()); }
    }
}
