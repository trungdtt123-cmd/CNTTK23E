using MediQueue.Web;
using MediQueue.Web.Clients;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace MediQueue.IntegrationTests.Web;

public sealed class MediQueueWebFactory : WebApplicationFactory<WebApplicationMarker>
{
    public FakeAccountApiClient AccountApi { get; } = new();
    public FakeDashboardApiClient DashboardApi { get; } = new();
    public FakeUsersApiClient UsersApi { get; } = new();
    public FakeCatalogApiClient CatalogApi { get; } = new();
    public FakeProfilesApiClient ProfilesApi { get; } = new();
    public FakeDoctorSchedulesApiClient SchedulesApi { get; } = new();
    public FakeTimeSlotsApiClient TimeSlotsApi { get; } = new();
    public FakeDoctorDiscoveryApiClient DiscoveryApi { get; } = new();
    public FakeAppointmentBookingApiClient BookingApi { get; } = new();
    public FakeQueueApiClient QueueApi { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("BackendApi:BaseAddress", "https://localhost:7101/");
        builder.ConfigureLogging(logging => logging.ClearProviders());
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IAccountApiClient>();
            services.AddSingleton<IAccountApiClient>(AccountApi);
            services.RemoveAll<IDashboardApiClient>();
            services.AddSingleton<IDashboardApiClient>(DashboardApi);
            services.RemoveAll<IUsersApiClient>();
            services.AddSingleton<IUsersApiClient>(UsersApi);
            services.RemoveAll<ICatalogApiClient>();
            services.AddSingleton<ICatalogApiClient>(CatalogApi);
            services.RemoveAll<IProfilesApiClient>();
            services.AddSingleton<IProfilesApiClient>(ProfilesApi);
            services.RemoveAll<IDoctorSchedulesApiClient>();
            services.AddSingleton<IDoctorSchedulesApiClient>(SchedulesApi);
            services.RemoveAll<ITimeSlotsApiClient>();
            services.AddSingleton<ITimeSlotsApiClient>(TimeSlotsApi);
            services.RemoveAll<IDoctorDiscoveryApiClient>();
            services.AddSingleton<IDoctorDiscoveryApiClient>(DiscoveryApi);
            services.RemoveAll<IAppointmentBookingApiClient>();
            services.AddSingleton<IAppointmentBookingApiClient>(BookingApi);
            services.RemoveAll<IQueueApiClient>();
            services.AddSingleton<IQueueApiClient>(QueueApi);
            services.RemoveAll<IDataProtectionProvider>();
            services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        });
    }
}
