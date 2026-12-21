using System.Net;
using System.Net.Http.Json;
using MediQueue.Contracts.Queues;
using MediQueue.Web.Clients;

namespace MediQueue.IntegrationTests.Web;

public sealed class QueueApiClientTests
{
    [Fact]
    public async Task Snapshot_request_uses_bearer_header_and_exact_appointment_filter()
    {
        Guid doctorId = Guid.NewGuid(), appointmentId = Guid.NewGuid();
        Uri? requested = null;
        string? authorization = null;
        var summary = new QueueSummaryDto(doctorId, "Bác sĩ An", "Nội khoa",
            new DateOnly(2027, 1, 4), 8, 5, 2, 1, 3, 1, 1, 12,
            DateTimeOffset.UtcNow, [], []);
        using var http = new HttpClient(new Handler(request =>
        {
            requested = request.RequestUri;
            authorization = request.Headers.Authorization?.ToString();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            { Content = JsonContent.Create(summary) });
        }))
        { BaseAddress = new Uri("https://localhost:7101/") };

        ApiClientResult<QueueSummaryDto> result = await new QueueApiClient(http).GetAsync(
            "server-only-token", doctorId, new DateOnly(2027, 1, 4), appointmentId,
            CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal($"/queues/{doctorId:D}", requested?.AbsolutePath);
        Assert.Contains("date=2027-01-04", requested?.Query);
        Assert.Contains($"appointmentId={appointmentId:D}", requested?.Query);
        Assert.Equal("Bearer server-only-token", authorization);
    }

    [Fact]
    public async Task Call_next_posts_once_with_bearer_and_idempotency_key()
    {
        Guid doctorId = Guid.NewGuid(), key = Guid.NewGuid();
        int calls = 0;
        using var http = new HttpClient(new Handler(request =>
        {
            calls++;
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal($"/queues/{doctorId:D}/call-next", request.RequestUri?.AbsolutePath);
            Assert.Equal("Bearer server-only-token", request.Headers.Authorization?.ToString());
            Assert.Equal(key.ToString("D"), request.Headers.GetValues("Idempotency-Key").Single());
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        }))
        { BaseAddress = new Uri("https://localhost:7101/") };

        ApiClientResult<QueueCommandResponse> result = await new QueueApiClient(http).CallNextAsync(
            "server-only-token", doctorId, key, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal(1, calls);
    }

    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> handle) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken) => handle(request);
    }
}
