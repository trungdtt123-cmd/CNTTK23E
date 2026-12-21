using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using MediQueue.Appointment.Api;
using MediQueue.Appointment.Api.Services;
using MediQueue.Appointment.Api.Services.Queues;
using MediQueue.Contracts.Queues;
using MediQueue.IntegrationTests.Dashboard;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace MediQueue.IntegrationTests.Queues;

public sealed class QueueQueryApiTests(QueueQueryApiFactory factory) : IClassFixture<QueueQueryApiFactory>
{
    private const string Path = "/queues/11111111-1111-1111-1111-111111111111";

    [Fact]
    public async Task Route_requires_authentication_and_rejects_invalid_date()
    {
        using HttpClient anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(Path)).StatusCode);
        using HttpClient patient = Client("Patient");
        Assert.Equal(HttpStatusCode.BadRequest, (await patient.GetAsync(Path + "?date=21-12-2026")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await patient.GetAsync(Path + "?date=2026-12-21")).StatusCode);
    }

    [Theory]
    [InlineData("Patient")]
    [InlineData("Doctor")]
    [InlineData("Receptionist")]
    [InlineData("Admin")]
    public async Task Four_roles_receive_minimal_queue_contract(string role)
    {
        using HttpClient client = Client(role);
        using HttpResponseMessage response = await client.GetAsync(Path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl!.ToString(), StringComparison.OrdinalIgnoreCase);
        QueueSummaryDto? summary = await response.Content.ReadFromJsonAsync<QueueSummaryDto>();
        Assert.NotNull(summary);
        Assert.Equal(1, summary.WaitingCount);
        string json = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("email", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("patientName", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("accessToken", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Patient_id_query_is_passed_to_service_without_patient_id_override()
    {
        using HttpClient client = Client("Patient");
        Guid id = Guid.NewGuid();
        using HttpResponseMessage response = await client.GetAsync(Path + $"?appointmentId={id:D}&patientId={Guid.NewGuid():D}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(id, factory.Service.LastAppointmentId);
    }

    [Fact]
    public async Task Doctor_options_are_staff_only()
    {
        using HttpClient patient = Client("Patient");
        Assert.Equal(HttpStatusCode.Forbidden, (await patient.GetAsync("/queues/doctors")).StatusCode);
        using HttpClient receptionist = Client("Receptionist");
        Assert.Equal(HttpStatusCode.OK, (await receptionist.GetAsync("/queues/doctors")).StatusCode);
    }

    private HttpClient Client(string role)
    {
        HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Role", role);
        return client;
    }
}

public sealed class QueueQueryApiFactory : WebApplicationFactory<ApiApplicationMarker>
{
    public FakeQueueQueryService Service { get; } = new();
    public FakeQueueCommandService Commands { get; } = new();
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:MediQueue", "Server=localhost;Database=MediQueueModelTests;Trusted_Connection=True;TrustServerCertificate=True;");
        builder.UseSetting("Jwt:Issuer", "MediQueue.Appointment.Api");
        builder.UseSetting("Jwt:Audience", "MediQueue.Web");
        builder.UseSetting("Jwt:SigningKey", Convert.ToBase64String(Enumerable.Range(1, 32).Select(x => (byte)x).ToArray()));
        builder.ConfigureLogging(logging => logging.ClearProviders());
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IQueueQueryService>();
            services.AddSingleton<IQueueQueryService>(Service);
            services.RemoveAll<IQueueCommandService>();
            services.AddSingleton<IQueueCommandService>(Commands);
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

public sealed class QueueCommandApiTests(QueueQueryApiFactory factory) : IClassFixture<QueueQueryApiFactory>
{
    private const string DoctorId = "11111111-1111-1111-1111-111111111111";
    private const string TicketId = "22222222-2222-2222-2222-222222222222";

    [Fact]
    public async Task Check_in_requires_receptionist_and_post()
    {
        using HttpClient anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync(
            $"/appointments/{TicketId}/check-in", null)).StatusCode);
        using HttpClient patient = Client("Patient");
        Assert.Equal(HttpStatusCode.Forbidden, (await patient.PostAsync(
            $"/appointments/{TicketId}/check-in", null)).StatusCode);
        using HttpClient receptionist = Client("Receptionist");
        Assert.Equal(HttpStatusCode.OK, (await receptionist.PostAsync(
            $"/appointments/{TicketId}/check-in", null)).StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await receptionist.GetAsync(
            $"/appointments/{TicketId}/check-in")).StatusCode);
    }

    [Fact]
    public async Task Call_next_requires_doctor_and_valid_idempotency_key()
    {
        using HttpClient admin = Client("Admin");
        using var forbidden = new HttpRequestMessage(HttpMethod.Post, $"/queues/{DoctorId}/call-next");
        forbidden.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.SendAsync(forbidden)).StatusCode);
        using HttpClient doctor = Client("Doctor");
        Assert.Equal(HttpStatusCode.BadRequest, (await doctor.PostAsync(
            $"/queues/{DoctorId}/call-next", null)).StatusCode);
        using var valid = new HttpRequestMessage(HttpMethod.Post, $"/queues/{DoctorId}/call-next");
        valid.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        Assert.Equal(HttpStatusCode.OK, (await doctor.SendAsync(valid)).StatusCode);
    }

    [Theory]
    [InlineData("complete")]
    [InlineData("no-show")]
    public async Task Ticket_commands_are_doctor_only(string action)
    {
        using HttpClient receptionist = Client("Receptionist");
        Assert.Equal(HttpStatusCode.Forbidden, (await receptionist.PostAsync(
            $"/queue-tickets/{TicketId}/{action}", null)).StatusCode);
        using HttpClient doctor = Client("Doctor");
        Assert.Equal(HttpStatusCode.OK, (await doctor.PostAsync(
            $"/queue-tickets/{TicketId}/{action}", null)).StatusCode);
    }

    private HttpClient Client(string role)
    {
        HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Role", role);
        return client;
    }
}

public sealed class FakeQueueCommandService : IQueueCommandService
{
    public Task<AccountServiceResult<CheckInResponse>> CheckInAsync(ClaimsPrincipal user,
        Guid appointmentId, CancellationToken ct) => Task.FromResult(
        AccountServiceResult<CheckInResponse>.Success(new(appointmentId, Guid.NewGuid(),
            DateTimeOffset.UtcNow, false, 3)));

    public Task<AccountServiceResult<QueueCommandResponse>> CallNextAsync(ClaimsPrincipal user,
        Guid doctorId, Guid idempotencyKey, CancellationToken ct) => Task.FromResult(
        AccountServiceResult<QueueCommandResponse>.Success(new("NoEligible", null, null, null, 3, null)));

    public Task<AccountServiceResult<QueueCommandResponse>> CompleteAsync(ClaimsPrincipal user,
        Guid ticketId, CancellationToken ct) => Task.FromResult(
        AccountServiceResult<QueueCommandResponse>.Success(new("Completed", ticketId, null, 1, 4,
            DateTimeOffset.UtcNow)));

    public Task<AccountServiceResult<QueueCommandResponse>> NoShowAsync(ClaimsPrincipal user,
        Guid ticketId, CancellationToken ct) => Task.FromResult(
        AccountServiceResult<QueueCommandResponse>.Success(new("NoShow", ticketId, null, 1, 4,
            DateTimeOffset.UtcNow)));
}

public sealed class FakeQueueQueryService : IQueueQueryService
{
    public Guid? LastAppointmentId { get; private set; }
    public Task<AccountServiceResult<IReadOnlyList<QueueDoctorOptionDto>>> GetDoctorsAsync(
        ClaimsPrincipal user, CancellationToken ct) => Task.FromResult(
            AccountServiceResult<IReadOnlyList<QueueDoctorOptionDto>>.Success(
                [new QueueDoctorOptionDto(Guid.NewGuid(), "Bác sĩ An", "Nội khoa")]));

    public Task<AccountServiceResult<QueueSummaryDto>> GetAsync(ClaimsPrincipal user, Guid doctorId,
        DateOnly? date, Guid? appointmentId, CancellationToken ct)
    {
        LastAppointmentId = appointmentId;
        return Task.FromResult(AccountServiceResult<QueueSummaryDto>.Success(new QueueSummaryDto(
            doctorId, "Bác sĩ An", "Nội khoa", date ?? new DateOnly(2026, 12, 21),
            8, 5, 1, 1, 2, 1, 1, 3, DateTimeOffset.UtcNow, [], [])));
    }
}
