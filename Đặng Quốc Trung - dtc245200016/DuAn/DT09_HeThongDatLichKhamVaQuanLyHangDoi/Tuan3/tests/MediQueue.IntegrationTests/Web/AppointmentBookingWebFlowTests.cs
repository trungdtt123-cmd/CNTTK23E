using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MediQueue.IntegrationTests.Web;

public sealed partial class AppointmentBookingWebFlowTests : IClassFixture<MediQueueWebFactory>
{
    private readonly MediQueueWebFactory factory;
    public AppointmentBookingWebFlowTests(MediQueueWebFactory factory) => this.factory = factory;

    [Fact]
    public async Task Patient_can_confirm_with_antiforgery_and_success_uses_redirect_get()
    {
        using HttpClient client = Client();
        await Login(client, "patient@mediqueue.test");
        string html = await (await client.GetAsync($"/my-appointments/confirm/{FakeAppointmentBookingApiClient.SlotId:D}"))
            .Content.ReadAsStringAsync();
        Assert.Contains("Bác sĩ An", WebUtility.HtmlDecode(html));
        Assert.DoesNotContain(FakeAccountApiClient.SecretToken, html);
        string bookingForm = Regex.Matches(html, "<form[^>]+>")
            .Select(match => match.Value)
            .Single(value => value.Contains("id=\"booking-form\"", StringComparison.Ordinal));
        string bookingAction = WebUtility.HtmlDecode(Regex.Match(bookingForm, "action=\"([^\"]+)\"").Groups[1].Value);
        Assert.Equal("/my-appointments/confirm", bookingAction);
        string antiforgery = Token().Match(html).Groups[1].Value;
        string keyInput = Regex.Matches(html, "<input[^>]+>")
            .Select(match => match.Value)
            .Single(value => value.Contains("name=\"IdempotencyKey\"", StringComparison.Ordinal));
        string key = Regex.Match(keyInput, "value=\"([^\"]+)\"").Groups[1].Value;
        Assert.True(Guid.TryParse(key, out Guid parsedKey));
        using HttpResponseMessage rejected = await client.PostAsync(bookingAction,
            new FormUrlEncodedContent(new Dictionary<string, string>
            { ["TimeSlotId"] = FakeAppointmentBookingApiClient.SlotId.ToString("D"), ["IdempotencyKey"] = key }));
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        using HttpResponseMessage booked = await client.PostAsync(bookingAction,
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["TimeSlotId"] = FakeAppointmentBookingApiClient.SlotId.ToString("D"),
                ["IdempotencyKey"] = key,
                ["__RequestVerificationToken"] = WebUtility.HtmlDecode(antiforgery)
            }));
        Assert.Equal(HttpStatusCode.Redirect, booked.StatusCode);
        Assert.Equal(parsedKey, factory.BookingApi.LastKey);
        using HttpResponseMessage details = await client.GetAsync(booked.Headers.Location);
        Assert.Equal(HttpStatusCode.OK, details.StatusCode);
        string success = WebUtility.HtmlDecode(await details.Content.ReadAsStringAsync());
        Assert.Contains("Đang chờ cấp số thứ tự", success);
        Assert.DoesNotContain(FakeAccountApiClient.SecretToken, success);
    }

    [Fact]
    public async Task Anonymous_is_redirected_to_login()
    {
        using HttpClient client = Client();
        Assert.Equal(HttpStatusCode.Redirect,
            (await client.GetAsync($"/my-appointments/confirm/{FakeAppointmentBookingApiClient.SlotId:D}")).StatusCode);
    }

    [Fact]
    public async Task Doctor_cannot_open_booking_form()
    {
        using HttpClient client = Client();
        await Login(client, "doctor@mediqueue.test");
        using HttpResponseMessage response = await client.GetAsync(
            $"/my-appointments/confirm/{FakeAppointmentBookingApiClient.SlotId:D}");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("access-denied", response.Headers.Location?.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Former_form_target_is_get_only_and_cannot_create_appointment()
    {
        using HttpClient client = Client();
        await Login(client, "patient@mediqueue.test");
        using HttpResponseMessage response = await client.PostAsync(
            $"/my-appointments/confirm/{FakeAppointmentBookingApiClient.SlotId:D}",
            new FormUrlEncodedContent(new Dictionary<string, string>()));
        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
    }

    [Fact]
    public async Task Network_failure_keeps_same_key_and_never_claims_success()
    {
        using HttpClient client = Client();
        await Login(client, "patient@mediqueue.test");
        string html = await (await client.GetAsync($"/my-appointments/confirm/{FakeAppointmentBookingApiClient.SlotId:D}"))
            .Content.ReadAsStringAsync();
        string keyInput = Regex.Matches(html, "<input[^>]+>")
            .Select(match => match.Value)
            .Single(value => value.Contains("name=\"IdempotencyKey\"", StringComparison.Ordinal));
        string key = Regex.Match(keyInput, "value=\"([^\"]+)\"").Groups[1].Value;
        factory.BookingApi.Unavailable = true;
        try
        {
            using HttpResponseMessage response = await client.PostAsync("/my-appointments/confirm",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["TimeSlotId"] = FakeAppointmentBookingApiClient.SlotId.ToString("D"),
                    ["IdempotencyKey"] = key,
                    ["__RequestVerificationToken"] = WebUtility.HtmlDecode(Token().Match(html).Groups[1].Value)
                }));
            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            string retry = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
            Assert.Contains(key, retry);
            Assert.Contains("Thử lại yêu cầu", retry);
            Assert.DoesNotContain("Đặt lịch khám thành công", retry);
        }
        finally { factory.BookingApi.Unavailable = false; }
    }

    [Fact]
    public async Task Appointment_list_detail_confirmation_post_and_redirect_get_are_routed_with_antiforgery()
    {
        using var isolated = new MediQueueWebFactory();
        using HttpClient client = isolated.CreateClient(new WebApplicationFactoryClientOptions
        { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
        await Login(client, "patient@mediqueue.test");
        using HttpResponseMessage list = await client.GetAsync("/my-appointments");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Contains("Bác sĩ An", WebUtility.HtmlDecode(await list.Content.ReadAsStringAsync()));
        string path = $"/my-appointments/{FakeAppointmentBookingApiClient.AppointmentId:D}";
        string html = await (await client.GetAsync(path)).Content.ReadAsStringAsync();
        Assert.Contains("Xác nhận hủy", WebUtility.HtmlDecode(html));
        string form = Regex.Matches(html, "<form[^>]+>").Select(x => x.Value)
            .Single(x => x.Contains("data-cancel-form", StringComparison.Ordinal));
        string action = WebUtility.HtmlDecode(Regex.Match(form, "action=\"([^\"]+)\"").Groups[1].Value);
        Assert.Equal(path + "/cancel", action);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync(action,
            new FormUrlEncodedContent(new Dictionary<string, string>()))).StatusCode);
        using HttpResponseMessage cancelled = await client.PostAsync(action,
            new FormUrlEncodedContent(new Dictionary<string, string>
            { ["__RequestVerificationToken"] = WebUtility.HtmlDecode(Token().Match(html).Groups[1].Value) }));
        Assert.Equal(HttpStatusCode.Redirect, cancelled.StatusCode);
        Assert.Equal(path, cancelled.Headers.Location?.ToString());
        Assert.True(isolated.BookingApi.Cancelled);
        string refreshed = WebUtility.HtmlDecode(await (await client.GetAsync(path)).Content.ReadAsStringAsync());
        Assert.Contains("Đã hủy", refreshed);
        Assert.DoesNotContain("data-cancel-form", refreshed);
        Assert.DoesNotContain(FakeAccountApiClient.SecretToken, refreshed);
    }

    private async Task Login(HttpClient client, string email)
    {
        string html = await (await client.GetAsync("/account/login")).Content.ReadAsStringAsync();
        using HttpResponseMessage response = await client.PostAsync("/account/login",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Email"] = email,
                ["Password"] = "a-valid-password",
                ["__RequestVerificationToken"] = WebUtility.HtmlDecode(Token().Match(html).Groups[1].Value)
            }));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    private HttpClient Client() => factory.CreateClient(new WebApplicationFactoryClientOptions
    { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex Token();
}
