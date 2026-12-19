using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using MediQueue.Appointment.Api;
using MediQueue.Appointment.Api.Services;
using MediQueue.Appointment.Api.Services.Scheduling;
using MediQueue.Contracts.Scheduling;
using MediQueue.IntegrationTests.Dashboard;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace MediQueue.IntegrationTests.Scheduling;

public sealed class TimeSlotApiTests : IClassFixture<TimeSlotApiFactory>
{
    private readonly TimeSlotApiFactory factory;
    public TimeSlotApiTests(TimeSlotApiFactory factory) => this.factory = factory;
    private HttpClient Client(string role)
    {
        HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Role", role);
        return client;
    }

    [Fact]
    public async Task Anonymous_and_patient_cannot_access_management()
    {
        using HttpClient anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/time-slots")).StatusCode);
        using HttpClient patient = Client("Patient");
        Assert.Equal(HttpStatusCode.Forbidden, (await patient.GetAsync("/api/time-slots")).StatusCode);
    }

    [Fact]
    public async Task Admin_can_preview_generate_and_manage()
    {
        using HttpClient admin = Client("Admin");
        var request = new TimeSlotGenerationRequest(Guid.NewGuid(), new(2027, 1, 4), new(2027, 1, 4), 30, 3);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/time-slots")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/time-slots/options")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync("/api/time-slots/preview", request)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync("/api/time-slots/generate", request)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/time-slots/{FakeTimeSlotService.Id}/capacity",
            new UpdateTimeSlotCapacityRequest(4, Convert.ToBase64String(new byte[8])))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync($"/api/time-slots/{FakeTimeSlotService.Id}/close", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/time-slots/generate", request with { Capacity = 99 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/time-slots/preview", request with { Capacity = 0 })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/time-slots/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task Doctor_and_receptionist_are_read_only()
    {
        using HttpClient doctor = Client("Doctor");
        using HttpClient receptionist = Client("Receptionist");
        Assert.Equal(HttpStatusCode.OK, (await doctor.GetAsync("/api/time-slots/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await doctor.GetAsync("/api/time-slots")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await doctor.PostAsJsonAsync("/api/time-slots/generate", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await receptionist.GetAsync("/api/time-slots")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await receptionist.PostAsJsonAsync("/api/time-slots/preview", new { })).StatusCode);
    }
}

public sealed class TimeSlotApiFactory : WebApplicationFactory<ApiApplicationMarker>
{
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
            services.RemoveAll<ITimeSlotService>();
            services.AddSingleton<ITimeSlotService, FakeTimeSlotService>();
            services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = DashboardTestAuthenticationHandler.TestScheme;
                options.DefaultChallengeScheme = DashboardTestAuthenticationHandler.TestScheme;
                options.DefaultForbidScheme = DashboardTestAuthenticationHandler.TestScheme;
            }).AddScheme<AuthenticationSchemeOptions, DashboardTestAuthenticationHandler>(DashboardTestAuthenticationHandler.TestScheme, _ => { });
        });
    }
}

internal sealed class FakeTimeSlotService : ITimeSlotService
{
    internal static readonly Guid Id = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static TimeSlotItem Item => new(Id, Guid.NewGuid(), Guid.NewGuid(), "Bác sĩ A", Guid.NewGuid(),
        "Nội khoa", Guid.NewGuid(), "P101", "Phòng 101",
        new DateTimeOffset(2027, 1, 4, 0, 30, 0, TimeSpan.Zero),
        new DateTimeOffset(2027, 1, 4, 1, 0, 0, TimeSpan.Zero), 3, 1, 2, true, Convert.ToBase64String(new byte[8]));
    public Task<AccountServiceResult<PagedTimeSlots>> ListAsync(TimeSlotQuery query, CancellationToken ct) =>
        Task.FromResult(AccountServiceResult<PagedTimeSlots>.Success(new([Item], 1, 10, 1, 1, new(1, 1, 0, 0))));
    public Task<AccountServiceResult<PagedTimeSlots>> MineAsync(ClaimsPrincipal user, TimeSlotQuery query, CancellationToken ct) => ListAsync(query, ct);
    public Task<AccountServiceResult<TimeSlotItem>> GetAsync(Guid id, CancellationToken ct) =>
        Task.FromResult(id == Id ? AccountServiceResult<TimeSlotItem>.Success(Item) :
            AccountServiceResult<TimeSlotItem>.Failure(new(404, "Không tìm thấy", "Khung giờ không tồn tại.")));
    public Task<AccountServiceResult<TimeSlotOptions>> OptionsAsync(CancellationToken ct) =>
        Task.FromResult(AccountServiceResult<TimeSlotOptions>.Success(new([], [], [], [])));
    public Task<AccountServiceResult<TimeSlotPreviewResponse>> PreviewAsync(TimeSlotGenerationRequest request, CancellationToken ct) =>
        Task.FromResult(AccountServiceResult<TimeSlotPreviewResponse>.Success(new(request.DoctorScheduleId,
            "Bác sĩ A", "Phòng 101", request.From, request.To, request.DurationMinutes, request.Capacity,
            1, 0, 0, 0, 0, request.Capacity, [new(request.From, new(7, 30), new(8, 0), "new")])));
    public Task<AccountServiceResult<TimeSlotGenerationResult>> GenerateAsync(ClaimsPrincipal user, TimeSlotGenerationRequest request, CancellationToken ct) =>
        Task.FromResult(request.Capacity == 99
            ? AccountServiceResult<TimeSlotGenerationResult>.Failure(new(409, "Xung đột", "Khung giờ giao nhau."))
            : AccountServiceResult<TimeSlotGenerationResult>.Success(new(1, 0, 0, 0)));
    public Task<AccountServiceResult<TimeSlotItem>> UpdateCapacityAsync(ClaimsPrincipal user, Guid id, UpdateTimeSlotCapacityRequest request, CancellationToken ct) =>
        Task.FromResult(AccountServiceResult<TimeSlotItem>.Success(Item));
    public Task<AccountServiceResult> SetOpenAsync(ClaimsPrincipal user, Guid id, bool open, CancellationToken ct) =>
        Task.FromResult(AccountServiceResult.Success());
}
