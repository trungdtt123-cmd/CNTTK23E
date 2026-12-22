using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MediQueue.IntegrationTests.Web;

public sealed partial class DoctorDiscoveryWebFlowTests : IClassFixture<MediQueueWebFactory>
{
    private readonly MediQueueWebFactory factory;
    public DoctorDiscoveryWebFlowTests(MediQueueWebFactory factory) => this.factory = factory;

    [Fact]
    public async Task Patient_can_search_and_view_slots_without_token_leak()
    {
        using HttpClient patient = Client();
        await Login(patient, "patient@mediqueue.test");
        using HttpResponseMessage search = await patient.GetAsync("/find-doctors?keyword=An");
        using HttpResponseMessage slots = await patient.GetAsync("/find-doctors/55555555-5555-5555-5555-555555555555/slots?date=2027-01-04");
        string html = WebUtility.HtmlDecode(await search.Content.ReadAsStringAsync() + await slots.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, search.StatusCode);
        Assert.Equal(HttpStatusCode.OK, slots.StatusCode);
        Assert.Contains("Bác sĩ An", html);
        Assert.Contains("Còn 1 chỗ", html);
        Assert.DoesNotContain(FakeAccountApiClient.SecretToken, html);
    }

    [Fact]
    public async Task Empty_search_and_empty_day_have_clear_messages()
    {
        using HttpClient patient = Client();
        await Login(patient, "patient@mediqueue.test");
        string search = await (await patient.GetAsync("/find-doctors?keyword=none")).Content.ReadAsStringAsync();
        string slots = await (await patient.GetAsync("/find-doctors/55555555-5555-5555-5555-555555555555/slots?date=2027-01-05")).Content.ReadAsStringAsync();
        Assert.Contains("Chưa tìm thấy bác sĩ phù hợp", WebUtility.HtmlDecode(search));
        Assert.Contains("Ngày này chưa có khung giờ phù hợp", WebUtility.HtmlDecode(slots));
    }

    [Fact]
    public async Task Anonymous_can_search_and_view_slots_but_booking_requires_login()
    {
        using HttpClient anonymous = Client();
        using HttpResponseMessage search = await anonymous.GetAsync("/find-doctors");
        using HttpResponseMessage slots = await anonymous.GetAsync("/find-doctors/55555555-5555-5555-5555-555555555555/slots?date=2027-01-04");
        Assert.Equal(HttpStatusCode.OK, search.StatusCode);
        Assert.Equal(HttpStatusCode.OK, slots.StatusCode);
        string html = await slots.Content.ReadAsStringAsync();
        Assert.Contains($"/my-appointments/confirm/{FakeDoctorDiscoveryApiClient.SlotId:D}", html);
        using HttpResponseMessage confirm = await anonymous.GetAsync($"/my-appointments/confirm/{FakeDoctorDiscoveryApiClient.SlotId:D}");
        Assert.Equal(HttpStatusCode.Redirect, confirm.StatusCode);
        Assert.Equal("/account/login", confirm.Headers.Location!.AbsolutePath);
        Assert.Contains(FakeDoctorDiscoveryApiClient.SlotId.ToString("D"), confirm.Headers.Location.Query);
    }

    [Fact]
    public async Task Patient_login_returns_to_selected_slot_without_creating_booking()
    {
        using HttpClient client = Client();
        Guid? previousBookingKey = factory.BookingApi.LastKey;
        string destination = $"/my-appointments/confirm/{FakeDoctorDiscoveryApiClient.SlotId:D}?doctorId=55555555-5555-5555-5555-555555555555&date=2027-01-04";
        using HttpResponseMessage loginPage = await client.GetAsync("/account/login?returnUrl=" + Uri.EscapeDataString(destination));
        string loginHtml = await loginPage.Content.ReadAsStringAsync();
        Assert.Contains(FakeDoctorDiscoveryApiClient.SlotId.ToString("D"), loginHtml);
        Match token = Token().Match(loginHtml);
        using HttpResponseMessage login = await client.PostAsync("/account/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = "patient@mediqueue.test",
            ["Password"] = "a-valid-password",
            ["ReturnUrl"] = destination,
            ["__RequestVerificationToken"] = WebUtility.HtmlDecode(token.Groups[1].Value)
        }));
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        Assert.Equal(destination, login.Headers.Location!.OriginalString);
        using HttpResponseMessage confirmation = await client.GetAsync(destination);
        string confirmationHtml = await confirmation.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, confirmation.StatusCode);
        Assert.Contains("Xác nhận đặt lịch", WebUtility.HtmlDecode(confirmationHtml));
        Assert.Equal(previousBookingKey, factory.BookingApi.LastKey);
    }

    [Fact]
    public async Task Changed_slot_shows_selection_link_and_never_submits_booking()
    {
        using HttpClient client = Client();
        await Login(client, "patient@mediqueue.test");
        factory.BookingApi.SlotUnavailable = true;
        try
        {
            using HttpResponseMessage response = await client.GetAsync(
                $"/my-appointments/confirm/{FakeDoctorDiscoveryApiClient.SlotId:D}?doctorId=55555555-5555-5555-5555-555555555555&date=2027-01-04");
            string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Contains("Khung giờ bạn chọn không còn khả dụng", html);
            Assert.Contains("/find-doctors/55555555-5555-5555-5555-555555555555/slots?date=2027-01-04", html);
            Assert.DoesNotContain("id=\"booking-form\"", html);
        }
        finally { factory.BookingApi.SlotUnavailable = false; }
    }

    [Fact]
    public async Task Register_keeps_safe_booking_intent_through_login_link()
    {
        using HttpClient client = Client();
        string destination = $"/my-appointments/confirm/{FakeDoctorDiscoveryApiClient.SlotId:D}";
        string html = await (await client.GetAsync("/account/register?returnUrl=" + Uri.EscapeDataString(destination)))
            .Content.ReadAsStringAsync();
        Assert.Contains(destination, WebUtility.HtmlDecode(html));
        Assert.Contains("/account/login?returnUrl=", html);
    }

    [Fact]
    public async Task Successful_patient_registration_returns_to_login_with_booking_intent()
    {
        using HttpClient client = Client();
        string destination = $"/my-appointments/confirm/{FakeDoctorDiscoveryApiClient.SlotId:D}";
        string page = await (await client.GetAsync("/account/register?returnUrl=" + Uri.EscapeDataString(destination)))
            .Content.ReadAsStringAsync();
        using HttpResponseMessage response = await client.PostAsync("/account/register", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["FullName"] = "Nguyễn An",
            ["Email"] = "newpatient@mediqueue.test",
            ["Password"] = "a-valid-password",
            ["ConfirmPassword"] = "a-valid-password",
            ["ReturnUrl"] = destination,
            ["__RequestVerificationToken"] = WebUtility.HtmlDecode(Token().Match(page).Groups[1].Value)
        }));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/account/login?", response.Headers.Location!.OriginalString);
        Assert.Contains(FakeDoctorDiscoveryApiClient.SlotId.ToString("D"), response.Headers.Location.OriginalString);
    }

    [Fact]
    public async Task Staff_login_from_booking_intent_goes_to_workspace()
    {
        using HttpClient client = Client();
        string destination = $"/my-appointments/confirm/{FakeDoctorDiscoveryApiClient.SlotId:D}";
        string loginHtml = await (await client.GetAsync("/account/login?returnUrl=" + Uri.EscapeDataString(destination)))
            .Content.ReadAsStringAsync();
        using HttpResponseMessage login = await client.PostAsync("/account/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = "admin@mediqueue.test",
            ["Password"] = "a-valid-password",
            ["ReturnUrl"] = destination,
            ["__RequestVerificationToken"] = WebUtility.HtmlDecode(Token().Match(loginHtml).Groups[1].Value)
        }));
        Assert.Equal("/dashboard", login.Headers.Location!.OriginalString);
    }

    [Theory]
    [InlineData("https://evil.example/path")]
    [InlineData("//evil.example/path")]
    [InlineData("/dashboard")]
    [InlineData("/api/users")]
    public async Task Login_rejects_non_booking_return_urls(string returnUrl)
    {
        using HttpClient client = Client();
        string html = await (await client.GetAsync("/account/login?returnUrl=" + Uri.EscapeDataString(returnUrl)))
            .Content.ReadAsStringAsync();
        Assert.DoesNotContain($"value=\"{returnUrl}\"", html, StringComparison.OrdinalIgnoreCase);
        using HttpResponseMessage login = await client.PostAsync("/account/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = "patient@mediqueue.test",
            ["Password"] = "a-valid-password",
            ["ReturnUrl"] = returnUrl,
            ["__RequestVerificationToken"] = WebUtility.HtmlDecode(Token().Match(html).Groups[1].Value)
        }));
        Assert.Equal("/dashboard", login.Headers.Location!.OriginalString);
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
