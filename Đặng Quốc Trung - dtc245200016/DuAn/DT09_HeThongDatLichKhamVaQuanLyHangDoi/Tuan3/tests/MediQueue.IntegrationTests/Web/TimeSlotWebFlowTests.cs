using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MediQueue.IntegrationTests.Web;

public sealed partial class TimeSlotWebFlowTests : IClassFixture<MediQueueWebFactory>
{
    private readonly MediQueueWebFactory factory;
    public TimeSlotWebFlowTests(MediQueueWebFactory factory) => this.factory = factory;

    [Theory]
    [InlineData("admin", "/TimeSlots", "Khung giờ khám")]
    [InlineData("doctor", "/TimeSlots/Me", "Khung giờ khám của tôi")]
    [InlineData("receptionist", "/TimeSlots", "Khung giờ khám")]
    public async Task Allowed_roles_render_without_jwt(string role, string url, string heading)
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
    public async Task Generate_page_has_antiforgery_and_patient_is_denied()
    {
        using HttpClient admin = Client();
        await Login(admin, "admin@mediqueue.test");
        string html = await (await admin.GetAsync("/TimeSlots/Generate")).Content.ReadAsStringAsync();
        Assert.Contains("__RequestVerificationToken", html);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync("/TimeSlots/Generate", null)).StatusCode);
        using HttpClient patient = Client();
        await Login(patient, "patient@mediqueue.test");
        using HttpResponseMessage denied = await patient.GetAsync("/TimeSlots");
        Assert.Equal(HttpStatusCode.Redirect, denied.StatusCode);
        Assert.Equal("/account/access-denied", denied.Headers.Location!.AbsolutePath);
    }

    [Fact]
    public async Task Empty_preview_explains_result_and_disables_confirmation()
    {
        using HttpClient admin = Client();
        await Login(admin, "admin@mediqueue.test");
        string page = await (await admin.GetAsync("/TimeSlots/Generate")).Content.ReadAsStringAsync();
        Match token = Token().Match(page);
        using HttpResponseMessage response = await admin.PostAsync("/TimeSlots/Preview", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["DoctorScheduleId"] = Guid.NewGuid().ToString(),
            ["From"] = "2027-01-04",
            ["To"] = "2027-01-04",
            ["DurationMinutes"] = "30",
            ["Capacity"] = "98",
            ["__RequestVerificationToken"] = WebUtility.HtmlDecode(token.Groups[1].Value)
        }));
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Không có khung giờ nào", html);
        Assert.Matches("disabled[^>]*>Xác nhận sinh khung giờ", html);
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
