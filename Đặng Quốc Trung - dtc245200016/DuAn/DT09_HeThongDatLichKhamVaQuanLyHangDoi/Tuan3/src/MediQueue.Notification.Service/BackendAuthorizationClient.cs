using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using MediQueue.Contracts.Appointments;
using MediQueue.Contracts.Authentication;

namespace MediQueue.Notification.Service;

public sealed class BackendAuthorizationClient(HttpClient http)
{
    public Task<AccountProfileResponse?> ProfileAsync(string token, CancellationToken ct) =>
        GetAsync<AccountProfileResponse>("api/account/me", token, ct);

    public Task<AppointmentBookingResponse?> AppointmentAsync(string token, Guid id, CancellationToken ct) =>
        GetAsync<AppointmentBookingResponse>($"appointments/{id:D}", token, ct);

    public async Task<bool> QueueAllowedAsync(string token, Guid doctorId, DateOnly date, CancellationToken ct)
    {
        using var request = NewRequest($"queues/{doctorId:D}?date={date:yyyy-MM-dd}", token);
        using var response = await http.SendAsync(request, ct);
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound)
            return false;
        response.EnsureSuccessStatusCode();
        return true;
    }

    private async Task<T?> GetAsync<T>(string path, string token, CancellationToken ct)
    {
        using var request = NewRequest(path, token);
        using var response = await http.SendAsync(request, ct);
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound)
            return default;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>(ct);
    }

    private static HttpRequestMessage NewRequest(string path, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }
}
