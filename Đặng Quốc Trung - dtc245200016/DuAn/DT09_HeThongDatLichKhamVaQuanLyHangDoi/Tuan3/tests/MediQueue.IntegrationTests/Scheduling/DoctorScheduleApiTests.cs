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

public sealed class DoctorScheduleApiTests : IClassFixture<DoctorScheduleApiFactory>
{
    private readonly DoctorScheduleApiFactory factory;
    public DoctorScheduleApiTests(DoctorScheduleApiFactory factory) => this.factory = factory;

    [Fact]
    public async Task Anonymous_and_patient_cannot_read_schedule()
    {
        using HttpClient anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/doctor-schedules")).StatusCode);
        using HttpClient patient = Client("Patient");
        Assert.Equal(HttpStatusCode.Forbidden, (await patient.GetAsync("/api/doctor-schedules")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await patient.GetAsync("/api/doctor-schedules/me")).StatusCode);
    }

    [Fact]
    public async Task Admin_can_query_create_update_and_toggle()
    {
        using HttpClient admin = Client("Admin");
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/doctor-schedules")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/doctor-schedules/options")).StatusCode);
        var request = new SaveDoctorScheduleRequest(Guid.NewGuid(), Guid.NewGuid(), DayOfWeek.Monday, new(8, 0), new(9, 0));
        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/doctor-schedules", request)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/doctor-schedules/{FakeDoctorScheduleService.Id}", request)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync($"/api/doctor-schedules/{FakeDoctorScheduleService.Id}/deactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/doctor-schedules/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/doctor-schedules", request with { DoctorId = Guid.Empty })).StatusCode);
    }

    [Fact]
    public async Task Doctor_and_receptionist_have_read_only_routes()
    {
        using HttpClient doctor = Client("Doctor");
        using HttpClient receptionist = Client("Receptionist");
        Assert.Equal(HttpStatusCode.OK, (await doctor.GetAsync("/api/doctor-schedules/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await doctor.GetAsync("/api/doctor-schedules")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await doctor.PostAsync($"/api/doctor-schedules/{FakeDoctorScheduleService.Id}/activate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await receptionist.GetAsync("/api/doctor-schedules")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await receptionist.GetAsync("/api/doctor-schedules/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await receptionist.PostAsync($"/api/doctor-schedules/{FakeDoctorScheduleService.Id}/activate", null)).StatusCode);
    }

    private HttpClient Client(string role)
    {
        HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Role", role);
        return client;
    }
}

public sealed class DoctorScheduleApiFactory : WebApplicationFactory<ApiApplicationMarker>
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
            services.RemoveAll<IDoctorScheduleService>();
            services.AddSingleton<IDoctorScheduleService, FakeDoctorScheduleService>();
            services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = DashboardTestAuthenticationHandler.TestScheme;
                options.DefaultChallengeScheme = DashboardTestAuthenticationHandler.TestScheme;
                options.DefaultForbidScheme = DashboardTestAuthenticationHandler.TestScheme;
            }).AddScheme<AuthenticationSchemeOptions, DashboardTestAuthenticationHandler>(DashboardTestAuthenticationHandler.TestScheme, _ => { });
        });
    }
}

internal sealed class FakeDoctorScheduleService : IDoctorScheduleService
{
    internal static readonly Guid Id = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static DoctorScheduleItem Item => new(Id, Guid.NewGuid(), "Bác sĩ A", Guid.NewGuid(), "Nội khoa",
        Guid.NewGuid(), "P101", "Phòng 101", DayOfWeek.Monday, new(8, 0), new(9, 0), true, 0);
    public Task<AccountServiceResult<PagedDoctorSchedules>> ListAsync(DoctorScheduleQuery q, CancellationToken ct) =>
        Task.FromResult(AccountServiceResult<PagedDoctorSchedules>.Success(new([Item], 1, 10, 1, 1, new(1, 1, 0))));
    public Task<AccountServiceResult<PagedDoctorSchedules>> MineAsync(ClaimsPrincipal user, DoctorScheduleQuery q, CancellationToken ct) => ListAsync(q, ct);
    public Task<AccountServiceResult<DoctorScheduleItem>> GetAsync(Guid id, CancellationToken ct) =>
        Task.FromResult(id == Id ? AccountServiceResult<DoctorScheduleItem>.Success(Item) :
            AccountServiceResult<DoctorScheduleItem>.Failure(new(404, "Không tìm thấy", "Lịch không tồn tại.")));
    public Task<AccountServiceResult<DoctorScheduleOptions>> OptionsAsync(CancellationToken ct) =>
        Task.FromResult(AccountServiceResult<DoctorScheduleOptions>.Success(new([], [], [])));
    public Task<AccountServiceResult<DoctorScheduleItem>> CreateAsync(ClaimsPrincipal user, SaveDoctorScheduleRequest request, CancellationToken ct) =>
        Task.FromResult(AccountServiceResult<DoctorScheduleItem>.Success(Item));
    public Task<AccountServiceResult<DoctorScheduleItem>> UpdateAsync(ClaimsPrincipal user, Guid id, SaveDoctorScheduleRequest request, CancellationToken ct) =>
        Task.FromResult(AccountServiceResult<DoctorScheduleItem>.Success(Item));
    public Task<AccountServiceResult> SetActiveAsync(ClaimsPrincipal user, Guid id, bool active, CancellationToken ct) =>
        Task.FromResult(AccountServiceResult.Success());
}
