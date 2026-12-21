using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using MediQueue.Contracts.Appointments;
using MediQueue.Contracts.Authentication;
using MediQueue.Notification.Service;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MediQueue.IntegrationTests.Notifications;

public sealed class NotificationHubTests
{
    private static readonly Guid OwnAppointment = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid OtherAppointment = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid OwnDoctor = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid OtherDoctor = Guid.Parse("44444444-4444-4444-4444-444444444444");

    [Fact]
    public async Task Anonymous_negotiate_is_rejected()
    {
        await using var factory = Factory();
        using HttpClient client = factory.CreateClient();
        using var response = await client.PostAsync("/hubs/queues/negotiate?negotiateVersion=1", null);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Patient_can_subscribe_only_own_appointment_and_cannot_join_arbitrary_group()
    {
        await using var factory = Factory();
        WebSocketClient client = factory.Server.CreateWebSocketClient();
        client.ConfigureRequest = request => request.Headers.Authorization = "Bearer patient";
        using WebSocket socket = await client.ConnectAsync(new Uri("ws://localhost/hubs/queues"), CancellationToken.None);
        await SendAsync(socket, "{\"protocol\":\"json\",\"version\":1}");
        Assert.Equal(JsonValueKind.Object, (await ReceiveAsync(socket)).ValueKind);
        await SendAsync(socket, $"{{\"type\":1,\"invocationId\":\"own\",\"target\":\"SubscribeAppointment\",\"arguments\":[\"{OwnAppointment:D}\"]}}");
        JsonElement own = await ReceiveAsync(socket);
        Assert.Equal(3, own.GetProperty("type").GetInt32());
        Assert.False(own.TryGetProperty("error", out _));
        Assert.Single(factory.Services.GetRequiredService<RealtimeSubscriptions>().ForGroup(
            RealtimeGroups.Appointment(OwnAppointment)));
        await factory.Services.GetRequiredService<RealtimeDispatcher>().QueueChangedAsync(
            new QueueChangedEvent(Guid.NewGuid(), OwnAppointment, OwnDoctor, new DateOnly(2026, 12, 21),
                1, 3, DateTimeOffset.UtcNow, Guid.NewGuid()), CancellationToken.None);
        JsonElement signal = await ReceiveAsync(socket);
        Assert.Equal("QueueChanged", signal.GetProperty("target").GetString());
        Assert.DoesNotContain("patientName", signal.ToString(), StringComparison.OrdinalIgnoreCase);
        await SendAsync(socket, $"{{\"type\":1,\"invocationId\":\"other\",\"target\":\"SubscribeAppointment\",\"arguments\":[\"{OtherAppointment:D}\"]}}");
        JsonElement other = await ReceiveAsync(socket);
        Assert.True(other.TryGetProperty("error", out _));
        Assert.Empty(factory.Services.GetRequiredService<RealtimeSubscriptions>().ForGroup(
            RealtimeGroups.Appointment(OtherAppointment)));
        await SendAsync(socket, "{\"type\":1,\"invocationId\":\"group\",\"target\":\"JoinGroup\",\"arguments\":[\"queue:any\"]}");
        Assert.True((await ReceiveAsync(socket)).TryGetProperty("error", out _));
    }

    [Fact]
    public async Task Doctor_cannot_subscribe_other_doctors_queue()
    {
        await using var factory = Factory();
        WebSocketClient client = factory.Server.CreateWebSocketClient();
        client.ConfigureRequest = request => request.Headers.Authorization = "Bearer doctor";
        using WebSocket socket = await client.ConnectAsync(new Uri("ws://localhost/hubs/queues"), CancellationToken.None);
        await SendAsync(socket, "{\"protocol\":\"json\",\"version\":1}");
        await ReceiveAsync(socket);
        await SendAsync(socket, $"{{\"type\":1,\"invocationId\":\"allowed\",\"target\":\"SubscribeQueue\",\"arguments\":[\"{OwnDoctor:D}\",\"2026-12-21\"]}}");
        Assert.False((await ReceiveAsync(socket)).TryGetProperty("error", out _));
        await SendAsync(socket, $"{{\"type\":1,\"invocationId\":\"denied\",\"target\":\"SubscribeQueue\",\"arguments\":[\"{OtherDoctor:D}\",\"2026-12-21\"]}}");
        Assert.True((await ReceiveAsync(socket)).TryGetProperty("error", out _));
        Assert.Empty(factory.Services.GetRequiredService<RealtimeSubscriptions>().ForGroup(
            RealtimeGroups.Queue(OtherDoctor, new(2026, 12, 21))));
    }

    [Fact]
    public async Task Revoked_subscription_is_removed_before_dispatch()
    {
        await using var factory = Factory();
        using HttpClient _ = factory.CreateClient();
        string group = RealtimeGroups.Appointment(OwnAppointment);
        var subscriptions = factory.Services.GetRequiredService<RealtimeSubscriptions>();
        subscriptions.Add(new("disconnected-test-client", group, "revoked", null, null, OwnAppointment));
        await factory.Services.GetRequiredService<RealtimeDispatcher>().QueueChangedAsync(
            new QueueChangedEvent(Guid.NewGuid(), OwnAppointment, OwnDoctor, new DateOnly(2026, 12, 21),
                1, 4, DateTimeOffset.UtcNow, Guid.NewGuid()), CancellationToken.None);
        Assert.Empty(subscriptions.ForGroup(group));
    }

    private static WebApplicationFactory<QueueHub> Factory() =>
        new WebApplicationFactory<QueueHub>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureLogging(logging => logging.ClearProviders());
            builder.ConfigureTestServices(services =>
            {
                services.AddDataProtection().UseEphemeralDataProtectionProvider();
                services.AddHttpClient<BackendAuthorizationClient>()
                    .ConfigurePrimaryHttpMessageHandler(() => new BackendHandler());
            });
        });

    private static Task SendAsync(WebSocket socket, string json) => socket.SendAsync(
        Encoding.UTF8.GetBytes(json + "\x1e"), WebSocketMessageType.Text, true, CancellationToken.None);

    private static async Task<JsonElement> ReceiveAsync(WebSocket socket)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        byte[] buffer = new byte[8192];
        WebSocketReceiveResult result = await socket.ReceiveAsync(buffer, timeout.Token);
        string frame = Encoding.UTF8.GetString(buffer, 0, result.Count).TrimEnd('\x1e');
        return JsonDocument.Parse(frame).RootElement.Clone();
    }

    private sealed class BackendHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            string? token = request.Headers.Authorization?.Parameter;
            string path = request.RequestUri!.AbsolutePath;
            if (path == "/api/account/me")
            {
                var profile = token switch
                {
                    "patient" => new AccountProfileResponse(Guid.NewGuid(), "Bệnh nhân", "patient@test.local",
                        null, "Patient", Guid.NewGuid(), null, null),
                    "doctor" => new AccountProfileResponse(Guid.NewGuid(), "Bác sĩ", "doctor@test.local",
                        null, "Doctor", null, OwnDoctor, null),
                    _ => null
                };
                return Task.FromResult(profile is null ? new HttpResponseMessage(HttpStatusCode.Unauthorized) :
                    new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(profile) });
            }
            if (path == $"/appointments/{OwnAppointment:D}" && token == "patient")
            {
                var item = new AppointmentBookingResponse(OwnAppointment, OwnDoctor, "Bác sĩ", "Nội khoa",
                    "Phòng 1", Guid.NewGuid(), new DateOnly(2026, 12, 21), new TimeOnly(9, 0),
                    new TimeOnly(9, 30), "Waiting", 1);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(item) });
            }
            if (path == $"/queues/{OwnDoctor:D}" && token == "doctor")
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden));
        }
    }
}
