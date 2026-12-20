using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using MediQueue.Appointment.Api;
using MediQueue.Appointment.Api.Services;
using MediQueue.Appointment.Api.Services.Appointments;
using MediQueue.Contracts.Appointments;
using MediQueue.IntegrationTests.Dashboard;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace MediQueue.IntegrationTests.Appointments;

public sealed class AppointmentBookingApiTests : IClassFixture<AppointmentBookingApiFactory>
{
    private readonly AppointmentBookingApiFactory factory;
    public AppointmentBookingApiTests(AppointmentBookingApiFactory factory) => this.factory = factory;

    [Fact]
    public async Task Required_route_enforces_patient_role_and_key_validation()
    {
        using HttpClient anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post(anonymous, AppointmentBookingApiFactory.OpenSlot, Guid.NewGuid())).StatusCode);
        using HttpClient doctor = Client("Doctor");
        Assert.Equal(HttpStatusCode.Forbidden, (await Post(doctor, AppointmentBookingApiFactory.OpenSlot, Guid.NewGuid())).StatusCode);
        using HttpClient patient = Client("Patient");
        using HttpResponseMessage missingKey = await patient.PostAsJsonAsync("/appointments", new CreateAppointmentRequest(AppointmentBookingApiFactory.OpenSlot));
        Assert.Equal(HttpStatusCode.BadRequest, missingKey.StatusCode);
        using HttpResponseMessage malformed = await Post(patient, AppointmentBookingApiFactory.OpenSlot, Guid.Empty);
        Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);
    }

    [Fact]
    public async Task Created_response_has_real_location_and_no_fake_queue_number()
    {
        using HttpClient patient = Client("Patient");
        using HttpResponseMessage response = await Post(patient, AppointmentBookingApiFactory.OpenSlot, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        AppointmentBookingResponse? body = await response.Content.ReadFromJsonAsync<AppointmentBookingResponse>();
        Assert.NotNull(body);
        Assert.Equal("PendingNumber", body.Status);
        Assert.Null(body.QueueNumber);
        Assert.Equal($"/appointments/{body.AppointmentId:D}", response.Headers.Location?.ToString());
        string json = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("passwordHash", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("securityStamp", json, StringComparison.OrdinalIgnoreCase);
        using HttpResponseMessage detail = await patient.GetAsync(response.Headers.Location);
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
    }

    [Fact]
    public async Task Conflict_not_found_and_ownership_are_mapped()
    {
        using HttpClient patient = Client("Patient");
        Assert.Equal(HttpStatusCode.NotFound, (await Post(patient, Guid.Empty, Guid.NewGuid())).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Post(patient, AppointmentBookingApiFactory.ClosedSlot, Guid.NewGuid())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await patient.GetAsync($"/appointments/{Guid.NewGuid():D}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync($"/appointments/{Guid.NewGuid():D}")).StatusCode);
    }

    [Fact]
    public async Task Required_list_and_delete_routes_enforce_authentication_and_scope()
    {
        using HttpClient anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/appointments")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.DeleteAsync($"/appointments/{Guid.NewGuid():D}")).StatusCode);
        using HttpClient patient = Client("Patient", Guid.NewGuid());
        using HttpResponseMessage created = await Post(patient, AppointmentBookingApiFactory.OpenSlot, Guid.NewGuid());
        Guid id = (await created.Content.ReadFromJsonAsync<AppointmentBookingResponse>())!.AppointmentId;
        Assert.Equal(HttpStatusCode.OK, (await patient.GetAsync("/appointments?page=1&pageSize=20")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await patient.DeleteAsync($"/appointments/{id:D}")).StatusCode);
        using HttpClient other = Client("Patient", Guid.NewGuid());
        Assert.Equal(HttpStatusCode.NotFound, (await other.DeleteAsync($"/appointments/{id:D}")).StatusCode);
        using HttpClient doctor = Client("Doctor");
        Assert.Equal(HttpStatusCode.Forbidden, (await doctor.DeleteAsync($"/appointments/{id:D}")).StatusCode);
    }

    [Fact]
    public async Task Same_key_replays_and_different_payload_conflicts_without_cross_user_leak()
    {
        Guid key = Guid.NewGuid();
        using HttpClient first = Client("Patient", Guid.NewGuid());
        using HttpResponseMessage created = await Post(first, AppointmentBookingApiFactory.OpenSlot, key);
        using HttpResponseMessage replay = await Post(first, AppointmentBookingApiFactory.OpenSlot, key);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
        Guid firstAppointmentId = (await created.Content.ReadFromJsonAsync<AppointmentBookingResponse>())!.AppointmentId;
        Assert.Equal(firstAppointmentId, (await replay.Content.ReadFromJsonAsync<AppointmentBookingResponse>())!.AppointmentId);
        Assert.Equal(HttpStatusCode.Conflict, (await Post(first, AppointmentBookingApiFactory.ClosedSlot, key)).StatusCode);
        using HttpClient other = Client("Patient", Guid.NewGuid());
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/appointments/{firstAppointmentId:D}")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Post(other, AppointmentBookingApiFactory.OpenSlot, key)).StatusCode);
    }

    [Fact]
    public async Task Overposted_patient_and_status_fields_are_ignored()
    {
        using HttpClient patient = Client("Patient");
        using var request = new HttpRequestMessage(HttpMethod.Post, "/appointments");
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        request.Content = JsonContent.Create(new
        {
            timeSlotId = AppointmentBookingApiFactory.OpenSlot,
            patientId = Guid.NewGuid(),
            status = "Serving",
            queueNumber = 999,
            capacity = 999
        });
        using HttpResponseMessage response = await patient.SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<AppointmentBookingResponse>();
        Assert.Equal("PendingNumber", body!.Status);
        Assert.Null(body.QueueNumber);
    }

    private HttpClient Client(string role, Guid? userId = null)
    {
        HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Role", role);
        if (userId.HasValue) client.DefaultRequestHeaders.Add("X-Test-UserId", userId.Value.ToString("D"));
        return client;
    }
    private static async Task<HttpResponseMessage> Post(HttpClient client, Guid slotId, Guid key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/appointments");
        request.Headers.Add("Idempotency-Key", key.ToString("D"));
        request.Content = JsonContent.Create(new CreateAppointmentRequest(slotId));
        return await client.SendAsync(request);
    }
}

public sealed class AppointmentBookingApiFactory : WebApplicationFactory<ApiApplicationMarker>
{
    public static readonly Guid OpenSlot = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid ClosedSlot = Guid.Parse("22222222-2222-2222-2222-222222222222");
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureLogging(logging => logging.ClearProviders());
        builder.UseSetting("ConnectionStrings:MediQueue", "Server=localhost;Database=MediQueueModelTests;Trusted_Connection=True;TrustServerCertificate=True;");
        builder.UseSetting("Jwt:Issuer", "MediQueue.Appointment.Api");
        builder.UseSetting("Jwt:Audience", "MediQueue.Web");
        builder.UseSetting("Jwt:SigningKey", Convert.ToBase64String(Enumerable.Range(1, 32).Select(x => (byte)x).ToArray()));
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IAppointmentBookingService>();
            services.RemoveAll<IAppointmentManagementService>();
            services.AddSingleton<FakeAppointmentBookingService>();
            services.AddSingleton<IAppointmentBookingService>(sp => sp.GetRequiredService<FakeAppointmentBookingService>());
            services.AddSingleton<IAppointmentManagementService, FakeAppointmentManagementService>();
            services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = DashboardTestAuthenticationHandler.TestScheme;
                options.DefaultChallengeScheme = DashboardTestAuthenticationHandler.TestScheme;
                options.DefaultForbidScheme = DashboardTestAuthenticationHandler.TestScheme;
            }).AddScheme<AuthenticationSchemeOptions, DashboardTestAuthenticationHandler>(DashboardTestAuthenticationHandler.TestScheme, _ => { });
        });
    }
}

internal sealed class FakeAppointmentBookingService : IAppointmentBookingService
{
    private readonly Dictionary<(Guid User, Guid Key), (Guid Slot, AppointmentBookingResponse Response)> bookings = [];
    public Task<AccountServiceResult<AppointmentBookingPreview>> PreviewAsync(ClaimsPrincipal user, Guid slotId, CancellationToken ct) =>
        Task.FromResult(slotId == AppointmentBookingApiFactory.OpenSlot
            ? AccountServiceResult<AppointmentBookingPreview>.Success(new(slotId, Guid.NewGuid(), "Bác sĩ An", "Nội khoa", "Phòng 101",
                new(2027, 1, 4), new(8, 0), new(8, 30), "Nguyễn An", "0900000000", 1))
            : AccountServiceResult<AppointmentBookingPreview>.Failure(new(409, "Khung giờ không khả dụng", "Khung giờ đã đóng.")));
    public Task<AccountServiceResult<AppointmentBookingResponse>> BookAsync(ClaimsPrincipal user, CreateAppointmentRequest request, Guid key, CancellationToken ct)
    {
        Guid actor = Guid.Parse(user.FindFirstValue("sub")!);
        if (bookings.TryGetValue((actor, key), out var previous))
            return Task.FromResult(previous.Slot == request.TimeSlotId
                ? AccountServiceResult<AppointmentBookingResponse>.Success(previous.Response)
                : AccountServiceResult<AppointmentBookingResponse>.Failure(new(409, "Mã đã dùng", "Yêu cầu khác.")));
        if (request.TimeSlotId == Guid.Empty) return Fail(404);
        if (request.TimeSlotId == AppointmentBookingApiFactory.ClosedSlot) return Fail(409);
        var response = new AppointmentBookingResponse(Guid.NewGuid(), Guid.NewGuid(), "Bác sĩ An", "Nội khoa",
            "Phòng 101", request.TimeSlotId, new(2027, 1, 4), new(8, 0), new(8, 30), "PendingNumber", null);
        bookings[(actor, key)] = (request.TimeSlotId, response);
        return Task.FromResult(AccountServiceResult<AppointmentBookingResponse>.Success(response));
    }
    public Task<AccountServiceResult<AppointmentBookingResponse>> FindBookedAsync(ClaimsPrincipal user, Guid id, CancellationToken ct)
    {
        Guid actor = Guid.Parse(user.FindFirstValue("sub")!);
        AppointmentBookingResponse? result = bookings.Where(x => x.Key.User == actor)
            .Select(x => x.Value.Response).FirstOrDefault(x => x.AppointmentId == id);
        return Task.FromResult(result is null
            ? AccountServiceResult<AppointmentBookingResponse>.Failure(new(404, "Không tìm thấy", "Lịch hẹn không thuộc tài khoản."))
            : AccountServiceResult<AppointmentBookingResponse>.Success(result));
    }
    private static Task<AccountServiceResult<AppointmentBookingResponse>> Fail(int status) =>
        Task.FromResult(AccountServiceResult<AppointmentBookingResponse>.Failure(new(status, "Không khả dụng", "Không thể đặt lịch.")));
}

internal sealed class FakeAppointmentManagementService(FakeAppointmentBookingService booking) : IAppointmentManagementService
{
    public async Task<AccountServiceResult<AppointmentBookingResponse>> GetAsync(ClaimsPrincipal user, Guid id, CancellationToken ct) =>
        await booking.FindBookedAsync(user, id, ct);

    public Task<AccountServiceResult<AppointmentPage>> ListAsync(ClaimsPrincipal user, AppointmentQuery query, CancellationToken ct) =>
        Task.FromResult(AccountServiceResult<AppointmentPage>.Success(new AppointmentPage([], 0, query.Page, query.PageSize)));

    public async Task<AccountServiceResult<AppointmentCancelled>> CancelAsync(ClaimsPrincipal user, Guid id, CancellationToken ct)
    {
        if (!user.IsInRole("Patient"))
            return AccountServiceResult<AppointmentCancelled>.Failure(new(403, "Không có quyền", "Không được hủy."));
        var found = await booking.FindBookedAsync(user, id, ct);
        return found.Succeeded
            ? AccountServiceResult<AppointmentCancelled>.Success(new(id, false))
            : AccountServiceResult<AppointmentCancelled>.Failure(found.Error!);
    }
}
