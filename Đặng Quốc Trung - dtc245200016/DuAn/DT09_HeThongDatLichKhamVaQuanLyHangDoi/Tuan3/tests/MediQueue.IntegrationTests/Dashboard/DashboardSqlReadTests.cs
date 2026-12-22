using System.Net;
using System.Net.Http.Json;
using MediQueue.Appointment.Api;
using MediQueue.Appointment.Api.Services.Dashboard;
using MediQueue.Contracts.Dashboard;
using MediQueue.Infrastructure.Persistence;
using MediQueue.IntegrationTests.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MediQueue.IntegrationTests.Dashboard;

public sealed class DashboardSqlReadTests
{
    [SqlServerFact]
    public async Task Admin_and_receptionist_dashboards_execute_against_sql_server_read_only()
    {
        string connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__MediQueue")!;
        var options = new DbContextOptionsBuilder<MediQueueDbContext>()
            .UseSqlServer(connectionString)
            .Options;
        await using var db = new MediQueueDbContext(options);
        var dashboard = new DashboardService(db);
        var operations = new OperationalSummaryService(db, TimeProvider.System);
        using var factory = new SqlDashboardApiFactory(connectionString);
        using HttpClient client = factory.CreateClient();

        foreach (string role in new[] { "Admin", "Receptionist" })
        {
            Guid userId = await (from userRole in db.UserRoles.AsNoTracking()
                                 join identityRole in db.Roles.AsNoTracking() on userRole.RoleId equals identityRole.Id
                                 where identityRole.Name == role
                                 select userRole.UserId).FirstAsync();
            var response = await dashboard.GetForUserAsync(userId, role, CancellationToken.None);
            Assert.NotNull(response);
            Assert.Equal(role, response.Role);

            var summary = await operations.GetAsync(userId, role, null, CancellationToken.None);
            Assert.NotNull(summary);
            var activity = await operations.DoctorsAsync(userId, role, summary.ServiceDate, 1,
                CancellationToken.None);
            Assert.NotNull(activity);

            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/dashboard/me");
            request.Headers.Add("X-Test-Role", role);
            request.Headers.Add("X-Test-UserId", userId.ToString());
            using HttpResponseMessage apiResponse = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.OK, apiResponse.StatusCode);
            DashboardResponse? apiDashboard = await apiResponse.Content.ReadFromJsonAsync<DashboardResponse>();
            Assert.NotNull(apiDashboard);
            Assert.Equal(role, apiDashboard.Role);
        }
    }
}

internal sealed class SqlDashboardApiFactory(string connectionString) : WebApplicationFactory<ApiApplicationMarker>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:MediQueue", connectionString);
        builder.UseSetting("Jwt:Issuer", "MediQueue.Appointment.Api");
        builder.UseSetting("Jwt:Audience", "MediQueue.Web");
        builder.UseSetting("Jwt:SigningKey", Convert.ToBase64String(Enumerable.Range(1, 32)
            .Select(value => (byte)value).ToArray()));
        builder.ConfigureTestServices(services =>
        {
            services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = DashboardTestAuthenticationHandler.TestScheme;
                options.DefaultChallengeScheme = DashboardTestAuthenticationHandler.TestScheme;
                options.DefaultForbidScheme = DashboardTestAuthenticationHandler.TestScheme;
            }).AddScheme<AuthenticationSchemeOptions, DashboardTestAuthenticationHandler>(
                DashboardTestAuthenticationHandler.TestScheme, _ => { });
        });
    }
}
