using System.Net;
using System.Net.Http.Json;
using MediQueue.Contracts.Appointments;
using MediQueue.Web.Clients;

namespace MediQueue.IntegrationTests.Web;

public sealed class AppointmentBookingApiClientTests
{
    [Fact]
    public async Task Book_sends_exact_route_and_deserializes_created_response()
    {
        Guid slotId = Guid.NewGuid(), key = Guid.NewGuid(), appointmentId = Guid.NewGuid();
        var expected = new AppointmentBookingResponse(appointmentId, Guid.NewGuid(), "Bác sĩ An",
            "Nội khoa", "Phòng 101", slotId, new(2027, 1, 4), new(8, 0), new(8, 30),
            "PendingNumber", null);
        string? path = null, header = null, authorization = null, body = null;
        using var http = new HttpClient(new CaptureHandler(async request =>
        {
            path = request.RequestUri?.AbsolutePath;
            header = request.Headers.GetValues("Idempotency-Key").Single();
            authorization = request.Headers.Authorization?.ToString();
            body = await request.Content!.ReadAsStringAsync();
            return new HttpResponseMessage(HttpStatusCode.Created) { Content = JsonContent.Create(expected) };
        }))
        { BaseAddress = new Uri("https://localhost:7101/") };
        var client = new AppointmentBookingApiClient(http);

        ApiClientResult<AppointmentBookingResponse> result = await client.BookAsync("test-token", slotId, key, CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal("/appointments", path);
        Assert.Equal(key.ToString("D"), header);
        Assert.Equal("Bearer test-token", authorization);
        Assert.Contains(slotId.ToString("D"), body, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(appointmentId, result.Value!.AppointmentId);
        Assert.Equal("PendingNumber", result.Value.Status);
        Assert.Null(result.Value.QueueNumber);
    }

    [Fact]
    public async Task Cancel_sends_delete_and_accepts_empty_204_without_deserializing()
    {
        Guid id = Guid.NewGuid();
        HttpMethod? method = null;
        string? path = null, authorization = null;
        using var http = new HttpClient(new CaptureHandler(request =>
        {
            method = request.Method;
            path = request.RequestUri?.AbsolutePath;
            authorization = request.Headers.Authorization?.ToString();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
        }))
        { BaseAddress = new Uri("https://localhost:7101/") };
        ApiClientResult result = await new AppointmentBookingApiClient(http)
            .CancelAsync("test-token", id, CancellationToken.None);
        Assert.True(result.Succeeded);
        Assert.Equal(HttpMethod.Delete, method);
        Assert.Equal($"/appointments/{id:D}", path);
        Assert.Equal("Bearer test-token", authorization);
    }

    private sealed class CaptureHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> handle) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            handle(request);
    }
}
