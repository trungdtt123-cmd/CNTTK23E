using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MediQueue.IntegrationTests.Web;

public sealed partial class DoctorScheduleWebFlowTests : IClassFixture<MediQueueWebFactory>
{
    private readonly MediQueueWebFactory factory;
    public DoctorScheduleWebFlowTests(MediQueueWebFactory factory) => this.factory = factory;

    [Theory]
    [InlineData("admin", "/DoctorSchedules", "Thêm lịch làm việc")]
    [InlineData("doctor", "/DoctorSchedules/Me", "Lịch làm việc của tôi")]
    [InlineData("receptionist", "/DoctorSchedules", "Lịch làm việc")]
    public async Task Allowed_roles_render_schedule_without_jwt(string role, string url, string heading)
    {
        using HttpClient client = Client();
        await Login(client, role + "@mediqueue.test");
        using HttpResponseMessage response = await client.GetAsync(url);
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(heading, html);
        Assert.Contains("Bác sĩ A", html);
        Assert.DoesNotContain(FakeAccountApiClient.SecretToken, html);
    }

    [Fact]
    public async Task Anonymous_and_patient_are_denied()
    {
        using HttpClient anonymous = Client();
        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync("/DoctorSchedules")).StatusCode);
        using HttpClient patient = Client();
        await Login(patient, "patient@mediqueue.test");
        using HttpResponseMessage response = await patient.GetAsync("/DoctorSchedules");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/account/access-denied", response.Headers.Location!.AbsolutePath);
    }

    [Fact]
    public async Task Command_requires_antiforgery_and_get_does_not_change_state()
    {
        using HttpClient admin = Client();
        await Login(admin, "admin@mediqueue.test");
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/DoctorSchedules/33333333-3333-3333-3333-333333333333/deactivate")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync("/DoctorSchedules/33333333-3333-3333-3333-333333333333/deactivate", null)).StatusCode);
    }

    private async Task Login(HttpClient client, string email)
    {
        string html = await (await client.GetAsync("/account/login")).Content.ReadAsStringAsync();
        Match token = Token().Match(html);
        using HttpResponseMessage response = await client.PostAsync("/account/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = email,
            ["Password"] = "a-valid-password",
            ["__RequestVerificationToken"] = WebUtility.HtmlDecode(token.Groups[1].Value)
        }));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }
    private HttpClient Client() => factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false,
        HandleCookies = true
    });
    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex Token();
}
