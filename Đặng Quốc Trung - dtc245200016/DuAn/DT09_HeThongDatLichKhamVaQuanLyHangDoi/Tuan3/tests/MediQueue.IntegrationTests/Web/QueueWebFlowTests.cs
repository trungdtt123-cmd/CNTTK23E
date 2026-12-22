using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MediQueue.IntegrationTests.Web;

public sealed class QueueWebFlowTests(MediQueueWebFactory factory) : IClassFixture<MediQueueWebFactory>
{
    [Fact]
    public async Task Realtime_proxy_requires_cookie_and_websocket_and_serves_local_client()
    {
        using HttpClient anonymous = Client();
        using HttpResponseMessage denied = await anonymous.GetAsync("/realtime/hubs/queues");
        Assert.Equal(HttpStatusCode.Redirect, denied.StatusCode);
        using var anonymousConnect = new HttpRequestMessage(HttpMethod.Connect, "/realtime/hubs/queues")
        { Version = HttpVersion.Version20 };
        using HttpResponseMessage deniedConnect = await anonymous.SendAsync(anonymousConnect);
        Assert.Equal(HttpStatusCode.Redirect, deniedConnect.StatusCode);

        using HttpClient patient = Client();
        await Login(patient, "patient@mediqueue.test");
        using HttpResponseMessage nonWebSocket = await patient.GetAsync("/realtime/hubs/queues");
        Assert.Equal(HttpStatusCode.Forbidden, nonWebSocket.StatusCode);
        using var connect = new HttpRequestMessage(HttpMethod.Connect, "/realtime/hubs/queues")
        { Version = HttpVersion.Version20 };
        using HttpResponseMessage nonWebSocketConnect = await patient.SendAsync(connect);
        Assert.Equal(HttpStatusCode.Forbidden, nonWebSocketConnect.StatusCode);
        using HttpResponseMessage script = await patient.GetAsync("/js/queue-realtime.js");
        Assert.Equal(HttpStatusCode.OK, script.StatusCode);
    }

    [Fact]
    public async Task Receptionist_sees_check_in_form_with_antiforgery_but_patient_does_not()
    {
        factory.BookingApi.StatusOverride = "Waiting";
        factory.BookingApi.QueueNumberOverride = 8;
        factory.QueueApi.EnableCheckIn = true;
        try
        {
            using HttpClient receptionist = Client();
            await Login(receptionist, "receptionist@mediqueue.test");
            string path = $"/my-appointments/{FakeAppointmentBookingApiClient.AppointmentId:D}";
            string html = WebUtility.HtmlDecode(await (await receptionist.GetAsync(path))
                .Content.ReadAsStringAsync());
            Assert.Contains("Xác nhận bệnh nhân đã đến", html);
            Assert.Contains("__RequestVerificationToken", html);
            Assert.Equal(HttpStatusCode.BadRequest, (await receptionist.PostAsync(
                path + "/check-in", null)).StatusCode);
            using HttpClient patient = Client();
            await Login(patient, "patient@mediqueue.test");
            string patientHtml = WebUtility.HtmlDecode(await (await patient.GetAsync(path))
                .Content.ReadAsStringAsync());
            Assert.DoesNotContain("Xác nhận bệnh nhân đã đến", patientHtml);
        }
        finally
        {
            factory.BookingApi.StatusOverride = null;
            factory.BookingApi.QueueNumberOverride = null;
            factory.QueueApi.EnableCheckIn = false;
        }
    }

    [Fact]
    public async Task Doctor_command_form_requires_antiforgery_and_admin_has_no_command_button()
    {
        factory.QueueApi.EnableCallNext = true;
        try
        {
            using HttpClient doctor = Client();
            await Login(doctor, "doctor@mediqueue.test");
            string html = WebUtility.HtmlDecode(await (await doctor.GetAsync(
                $"/queue-overview?doctorId={FakeQueueApiClient.DoctorId:D}&date=2027-01-04"))
                .Content.ReadAsStringAsync());
            Assert.Contains("Gọi bệnh nhân tiếp theo", html);
            Assert.Contains("idempotencyKey", html);
            Assert.Contains("__RequestVerificationToken", html);
            Assert.Equal(HttpStatusCode.BadRequest, (await doctor.PostAsync("/queue-overview/call-next",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["doctorId"] = FakeQueueApiClient.DoctorId.ToString("D"),
                    ["date"] = "2027-01-04",
                    ["idempotencyKey"] = Guid.NewGuid().ToString("D")
                }))).StatusCode);
            using HttpClient admin = Client();
            await Login(admin, "admin@mediqueue.test");
            string adminHtml = WebUtility.HtmlDecode(await (await admin.GetAsync(
                $"/queue-overview?doctorId={FakeQueueApiClient.DoctorId:D}&date=2027-01-04"))
                .Content.ReadAsStringAsync());
            Assert.DoesNotContain("Gọi bệnh nhân tiếp theo", adminHtml);
            Assert.DoesNotContain("<th>Bệnh nhân</th>", adminHtml);
            Assert.DoesNotContain("<p>Bệnh nhân:", adminHtml);
        }
        finally { factory.QueueApi.EnableCallNext = false; }
    }

    [Fact]
    public async Task Patient_details_shows_pending_number_without_other_patient_data()
    {
        using HttpClient client = Client();
        await Login(client, "patient@mediqueue.test");
        string html = WebUtility.HtmlDecode(await (await client.GetAsync(
            $"/my-appointments/{FakeAppointmentBookingApiClient.AppointmentId:D}"))
            .Content.ReadAsStringAsync());
        Assert.Contains("Theo dõi hàng đợi", html);
        Assert.Contains("Đang chờ cấp số thứ tự", html);
        Assert.Contains("data-pending-help", html);
        Assert.Contains("aria-busy=\"true\"", html);
        Assert.Contains("Hệ thống đang cấp số thứ tự cho bạn", html);
        Assert.Contains("Làm mới dữ liệu", html);
        Assert.Contains("data-realtime-kind=\"appointment\"", html);
        Assert.Contains("data-realtime-status", html);
        Assert.Contains("queue-realtime.js", html);
        Assert.Contains($"data-appointment-id=\"{FakeAppointmentBookingApiClient.AppointmentId:D}\"", html,
            StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(FakeAccountApiClient.SecretToken, html);
    }

    [Fact]
    public async Task Patient_waiting_view_shows_actual_number_and_people_ahead()
    {
        factory.BookingApi.StatusOverride = "Waiting";
        factory.BookingApi.QueueNumberOverride = 8;
        factory.QueueApi.VisitStatus = "Waiting";
        factory.QueueApi.VisitNumber = 8;
        try
        {
            using HttpClient client = Client();
            await Login(client, "patient@mediqueue.test");
            string html = WebUtility.HtmlDecode(await (await client.GetAsync(
                $"/my-appointments/{FakeAppointmentBookingApiClient.AppointmentId:D}"))
                .Content.ReadAsStringAsync());
            Assert.Contains("008", html);
            Assert.DoesNotContain("data-pending-help", html);
            Assert.Contains("data-appointment-status=\"Waiting\"", html);
            Assert.Contains("queue-realtime.js", html);
            Assert.Contains("data-realtime-kind=\"appointment\"", html);
            Assert.Contains("Đang chờ trước bạn", html);
            Assert.Contains("Tổng số lượt đang chờ: 2", html);
            Assert.DoesNotContain(FakeAccountApiClient.SecretToken, html);
        }
        finally
        {
            factory.BookingApi.StatusOverride = null;
            factory.BookingApi.QueueNumberOverride = null;
            factory.QueueApi.VisitStatus = "PendingNumber";
            factory.QueueApi.VisitNumber = null;
        }
    }

    [Fact]
    public async Task Cancelled_visit_does_not_claim_patient_is_waiting()
    {
        factory.BookingApi.StatusOverride = "Cancelled";
        factory.QueueApi.VisitStatus = "Cancelled";
        try
        {
            using HttpClient client = Client();
            await Login(client, "patient@mediqueue.test");
            string html = WebUtility.HtmlDecode(await (await client.GetAsync(
                $"/my-appointments/{FakeAppointmentBookingApiClient.AppointmentId:D}"))
                .Content.ReadAsStringAsync());
            Assert.Contains("không còn trong hàng đợi", html);
            Assert.DoesNotContain("Đang chờ trước bạn", html);
        }
        finally
        {
            factory.BookingApi.StatusOverride = null;
            factory.QueueApi.VisitStatus = "PendingNumber";
        }
    }

    [Fact]
    public async Task Queue_api_failure_shows_retry_instead_of_fake_number()
    {
        factory.QueueApi.Unavailable = true;
        try
        {
            using HttpClient client = Client();
            await Login(client, "patient@mediqueue.test");
            string html = WebUtility.HtmlDecode(await (await client.GetAsync(
                $"/my-appointments/{FakeAppointmentBookingApiClient.AppointmentId:D}"))
                .Content.ReadAsStringAsync());
            Assert.Contains("Chưa tải được hàng đợi", html);
            Assert.Contains("Làm mới dữ liệu", html);
            Assert.DoesNotContain("Đang chờ trước bạn", html);
        }
        finally { factory.QueueApi.Unavailable = false; }
    }

    [Theory]
    [InlineData("doctor@mediqueue.test")]
    [InlineData("receptionist@mediqueue.test")]
    [InlineData("admin@mediqueue.test")]
    public async Task Staff_can_open_queue_overview_without_a_write_action(string email)
    {
        using HttpClient client = Client();
        await Login(client, email);
        string html = WebUtility.HtmlDecode(await (await client.GetAsync(
            $"/queue-overview?doctorId={FakeQueueApiClient.DoctorId:D}&date=2027-01-04"))
            .Content.ReadAsStringAsync());
        Assert.Contains("Tra cứu hàng đợi", html);
        Assert.Contains("Đang phục vụ", html);
        Assert.Contains("Phòng 101", html);
        Assert.DoesNotContain(FakeAccountApiClient.SecretToken, html);
    }

    [Fact]
    public async Task Queue_defaults_to_vietnam_date_and_hides_technical_version()
    {
        using HttpClient client = Client();
        await Login(client, "doctor@mediqueue.test");
        string html = WebUtility.HtmlDecode(await (await client.GetAsync("/queue-overview"))
            .Content.ReadAsStringAsync());
        string today = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).ToString("yyyy-MM-dd");
        Assert.Contains($"name=\"date\" value=\"{today}\"", html);
        Assert.Contains("Danh sách lượt khám", html);
        Assert.Contains("staff-queue-mobile", html);
        Assert.DoesNotContain("Phiên bản hàng đợi:", html);
    }

    [Fact]
    public async Task Call_next_timeout_keeps_same_idempotency_key_on_retry_form()
    {
        factory.QueueApi.EnableCallNext = true;
        factory.QueueApi.CallNextUnavailable = true;
        try
        {
            using HttpClient client = Client();
            await Login(client, "doctor@mediqueue.test");
            string path = $"/queue-overview?doctorId={FakeQueueApiClient.DoctorId:D}&date=2027-01-04";
            string html = await (await client.GetAsync(path)).Content.ReadAsStringAsync();
            string key = Regex.Match(html, "name=\"idempotencyKey\" value=\"([^\"]+)\"").Groups[1].Value;
            string antiforgery = WebUtility.HtmlDecode(Regex.Match(html,
                "name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"").Groups[1].Value);
            Assert.True(Guid.TryParse(key, out Guid parsedKey));
            using HttpResponseMessage response = await client.PostAsync("/queue-overview/call-next",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["doctorId"] = FakeQueueApiClient.DoctorId.ToString("D"),
                    ["date"] = "2027-01-04",
                    ["idempotencyKey"] = key,
                    ["__RequestVerificationToken"] = antiforgery
                }));
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Equal(parsedKey, factory.QueueApi.LastCallNextKey);
            Assert.Contains($"retryKey={key}", response.Headers.Location!.OriginalString);
            string retry = await (await client.GetAsync(response.Headers.Location!)).Content.ReadAsStringAsync();
            string retryKey = Regex.Match(retry, "name=\"idempotencyKey\" value=\"([^\"]+)\"").Groups[1].Value;
            Assert.Equal(key, retryKey);
        }
        finally
        {
            factory.QueueApi.EnableCallNext = false;
            factory.QueueApi.CallNextUnavailable = false;
        }
    }

    [Fact]
    public async Task Anonymous_cannot_open_queue_overview()
    {
        using HttpClient client = Client();
        using HttpResponseMessage response = await client.GetAsync("/queue-overview");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    private async Task Login(HttpClient client, string email)
    {
        string html = await (await client.GetAsync("/account/login")).Content.ReadAsStringAsync();
        string antiforgery = Regex.Match(html,
            "name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"").Groups[1].Value;
        using HttpResponseMessage response = await client.PostAsync("/account/login",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Email"] = email,
                ["Password"] = "a-valid-password",
                ["__RequestVerificationToken"] = WebUtility.HtmlDecode(antiforgery)
            }));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    private HttpClient Client() => factory.CreateClient(new WebApplicationFactoryClientOptions
    { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
}
