using System.Net;
using MediQueue.Appointment.Api;
using MediQueue.Appointment.Api.Services;
using MediQueue.Appointment.Api.Services.Discovery;
using MediQueue.Contracts.Discovery;
using MediQueue.IntegrationTests.Dashboard;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace MediQueue.IntegrationTests.Discovery;

public sealed class DoctorDiscoveryApiTests : IClassFixture<DoctorDiscoveryApiFactory>
{
    private readonly DoctorDiscoveryApiFactory factory;
    public DoctorDiscoveryApiTests(DoctorDiscoveryApiFactory factory) => this.factory = factory;

    [Fact]
    public async Task Patient_can_call_exact_required_routes_without_identity_data()
    {
        using HttpClient patient = Client("Patient");
        using HttpResponseMessage doctors = await patient.GetAsync("/doctors?keyword=An&page=1&pageSize=10");
        using HttpResponseMessage slots = await patient.GetAsync($"/doctors/{FakeDoctorDiscoveryService.Id}/slots?date=2027-01-04");
        Assert.Equal(HttpStatusCode.OK, doctors.StatusCode);
        Assert.Equal(HttpStatusCode.OK, slots.StatusCode);
        string body = await doctors.Content.ReadAsStringAsync() + await slots.Content.ReadAsStringAsync();
        Assert.Contains("Bác sĩ An", body);
        Assert.DoesNotContain("passwordHash", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("securityStamp", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("patientId", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Anonymous_can_discover_but_management_route_stays_restricted()
    {
        using HttpClient anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync("/doctors")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync($"/doctors/{FakeDoctorDiscoveryService.Id}/slots?date=2027-01-04")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/doctors")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync("/appointments", null)).StatusCode);
        using HttpClient patient = Client("Patient");
        Assert.Equal(HttpStatusCode.Forbidden, (await patient.GetAsync("/api/doctors")).StatusCode);
    }

    [Fact]
    public async Task Invalid_filter_and_missing_doctor_have_expected_status()
    {
        using HttpClient patient = Client("Patient");
        Assert.Equal(HttpStatusCode.BadRequest, (await patient.GetAsync("/doctors?page=0")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await patient.GetAsync($"/doctors/{FakeDoctorDiscoveryService.Id}/slots?date=2027-01-04&fromDate=2027-01-05")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await patient.GetAsync($"/doctors/{Guid.NewGuid()}/slots")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await patient.GetAsync($"/doctors/{FakeDoctorDiscoveryService.Id}/slots?date=2027-01-05")).StatusCode);
    }

    private HttpClient Client(string role)
    {
        HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Role", role);
        return client;
    }
}

public sealed class DoctorDiscoveryApiFactory : WebApplicationFactory<ApiApplicationMarker>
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
            services.RemoveAll<IDoctorDiscoveryService>();
            services.AddSingleton<IDoctorDiscoveryService, FakeDoctorDiscoveryService>();
            services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = DashboardTestAuthenticationHandler.TestScheme;
                options.DefaultChallengeScheme = DashboardTestAuthenticationHandler.TestScheme;
                options.DefaultForbidScheme = DashboardTestAuthenticationHandler.TestScheme;
            }).AddScheme<AuthenticationSchemeOptions, DashboardTestAuthenticationHandler>(DashboardTestAuthenticationHandler.TestScheme, _ => { });
        });
    }
}

internal sealed class FakeDoctorDiscoveryService : IDoctorDiscoveryService
{
    internal static readonly Guid Id = Guid.Parse("55555555-5555-5555-5555-555555555555");
    public Task<AccountServiceResult<DoctorDiscoveryPage>> SearchAsync(DoctorDiscoveryQuery query, CancellationToken ct)
    {
        if (query.Page < 1) return Task.FromResult(AccountServiceResult<DoctorDiscoveryPage>.Failure(new(400, "Sai bộ lọc", "Trang không hợp lệ.")));
        DoctorDiscoveryPage page = new([new(Id, "Bác sĩ An", Guid.NewGuid(), "Nội khoa", true,
            new DateTimeOffset(2027, 1, 4, 1, 0, 0, TimeSpan.Zero), "Phòng 101")],
            1, 10, 1, 1, [], []);
        return Task.FromResult(AccountServiceResult<DoctorDiscoveryPage>.Success(page));
    }
    public Task<AccountServiceResult<DoctorAvailableSlotsPage>> SlotsAsync(Guid id, AvailableSlotsQuery query, CancellationToken ct)
    {
        if (id != Id) return Task.FromResult(AccountServiceResult<DoctorAvailableSlotsPage>.Failure(new(404, "Không tìm thấy", "Bác sĩ không tồn tại.")));
        if (query.Date.HasValue && query.FromDate.HasValue)
            return Task.FromResult(AccountServiceResult<DoctorAvailableSlotsPage>.Failure(new(400, "Sai bộ lọc", "Ngày mâu thuẫn.")));
        DateOnly date = query.Date ?? new DateOnly(2027, 1, 4);
        DiscoverableTimeSlot[] items = date == new DateOnly(2027, 1, 4)
            ? [new(Guid.NewGuid(), Id, "Bác sĩ An", "Nội khoa", Guid.NewGuid(), "Phòng 101",
                date, new(8, 0), new(8, 30), 3, 2, 1, true, false)] : [];
        return Task.FromResult(AccountServiceResult<DoctorAvailableSlotsPage>.Success(new(Id, "Bác sĩ An",
            "Nội khoa", date, date, items, 1, 20, items.Length, items.Length == 0 ? 0 : 1)));
    }
}
