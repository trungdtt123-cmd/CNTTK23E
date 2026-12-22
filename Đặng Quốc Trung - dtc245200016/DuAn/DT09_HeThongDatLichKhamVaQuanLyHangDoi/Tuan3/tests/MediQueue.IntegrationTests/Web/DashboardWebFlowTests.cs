using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MediQueue.IntegrationTests.Web;

public sealed partial class DashboardWebFlowTests : IClassFixture<MediQueueWebFactory>
{
    private readonly MediQueueWebFactory factory;

    public DashboardWebFlowTests(MediQueueWebFactory factory) => this.factory = factory;

    [Fact]
    public async Task Anonymous_dashboard_redirects_to_shared_login()
    {
        using HttpClient client = CreateClient();
        using HttpResponseMessage response = await client.GetAsync("/dashboard");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/account/login", response.Headers.Location!.AbsolutePath);
        Assert.Contains("returnUrl=%2Fdashboard", response.Headers.Location.Query, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("admin@mediqueue.test", "Quản trị hệ thống", "Tổng quan quản trị")]
    [InlineData("doctor@mediqueue.test", "Không gian bác sĩ", "Tổng quan bác sĩ")]
    [InlineData("receptionist@mediqueue.test", "Không gian lễ tân", "Tổng quan lễ tân")]
    [InlineData("patient@mediqueue.test", "Không gian bệnh nhân", "Tổng quan bệnh nhân")]
    public async Task Login_redirects_to_role_dashboard_with_shared_workspace(
        string email,
        string expectedContent,
        string expectedTitle)
    {
        using HttpClient client = CreateClient();
        using HttpResponseMessage login = await LoginAsync(client, email);
        Assert.Equal("/dashboard", login.Headers.Location!.OriginalString);

        using HttpResponseMessage dashboard = await client.GetAsync("/dashboard");
        string html = WebUtility.HtmlDecode(await dashboard.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, dashboard.StatusCode);
        Assert.Contains(expectedContent, html, StringComparison.Ordinal);
        Assert.Contains(expectedTitle, html, StringComparison.Ordinal);
        Assert.Contains("data-dashboard-shell", html, StringComparison.Ordinal);
        Assert.Contains("sidebar-preference-collapsed", html, StringComparison.Ordinal);
        Assert.Contains("/fonts/BeVietnamPro-Regular", html, StringComparison.Ordinal);
        Assert.Contains("/fonts/BeVietnamPro-Medium", html, StringComparison.Ordinal);
        Assert.Contains("/fonts/BeVietnamPro-Bold", html, StringComparison.Ordinal);
        Assert.DoesNotContain("dashboard-main page-enter", html, StringComparison.Ordinal);
        Assert.Contains("Hồ sơ cá nhân", html, StringComparison.Ordinal);
        Assert.Contains("Đổi mật khẩu", html, StringComparison.Ordinal);
        Assert.DoesNotContain(FakeAccountApiClient.SecretToken, html, StringComparison.Ordinal);
        Assert.DoesNotContain("Quản lý lịch hẹn", html, StringComparison.Ordinal);
        Assert.DoesNotContain("giai đoạn", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("MediQueue Workspace", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Patient_dashboard_uses_own_appointment_query_and_shows_next_visit()
    {
        using HttpClient client = CreateClient();
        await LoginAsync(client, "patient@mediqueue.test");
        string html = WebUtility.HtmlDecode(await (await client.GetAsync("/dashboard"))
            .Content.ReadAsStringAsync());
        Assert.Contains("Lịch khám sắp tới", html);
        Assert.Contains("Bác sĩ An", html);
        Assert.Contains("Đang cấp số", html);
        Assert.Contains($"/my-appointments/{FakeAppointmentBookingApiClient.AppointmentId:D}", html,
            StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(FakeAccountApiClient.SecretToken, html);
    }

    [Fact]
    public async Task Patient_dashboard_displays_two_distinct_appointments_and_direct_all_link()
    {
        Guid secondId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
        factory.BookingApi.ExtraAppointments = [new(secondId, Guid.NewGuid(), "Bác sĩ Bình",
            "Tim mạch", "Phòng 202", Guid.NewGuid(), new(2027, 1, 5), new(9, 0), new(9, 30),
            "PendingNumber", null)];
        try
        {
            using HttpClient client = CreateClient();
            await LoginAsync(client, "patient@mediqueue.test");
            string html = WebUtility.HtmlDecode(await (await client.GetAsync("/dashboard"))
                .Content.ReadAsStringAsync());
            Assert.Contains($"data-dashboard-appointment=\"{FakeAppointmentBookingApiClient.AppointmentId:D}\"", html);
            Assert.Contains($"data-dashboard-appointment=\"{secondId:D}\"", html);
            Assert.Contains($"/my-appointments/{FakeAppointmentBookingApiClient.AppointmentId:D}", html);
            Assert.Contains($"/my-appointments/{secondId:D}", html);
            Assert.Contains("Bác sĩ An", html);
            Assert.Contains("Bác sĩ Bình", html);
            Assert.Contains("href=\"/my-appointments\"", html);
            Assert.Contains("dashboard-appointments.js", html);
        }
        finally { factory.BookingApi.ExtraAppointments = []; }
    }

    [Fact]
    public async Task Patient_dashboard_paginates_large_attention_list()
    {
        factory.BookingApi.ExtraAppointments = Enumerable.Range(1, 11).Select(i =>
            new MediQueue.Contracts.Appointments.AppointmentBookingResponse(Guid.NewGuid(), Guid.NewGuid(),
                $"Bác sĩ {i}", "Nội khoa", "Phòng 101", Guid.NewGuid(), new(2027, 1, 5),
                new(8, 0), new(8, 30), "Waiting", i)).ToArray();
        try
        {
            using HttpClient client = CreateClient();
            await LoginAsync(client, "patient@mediqueue.test");
            string first = await (await client.GetAsync("/dashboard")).Content.ReadAsStringAsync();
            string second = await (await client.GetAsync("/dashboard?page=2")).Content.ReadAsStringAsync();
            Assert.Equal(10, Regex.Matches(first, "data-dashboard-appointment=").Count);
            Assert.Equal(2, Regex.Matches(second, "data-dashboard-appointment=").Count);
            Assert.Contains("/dashboard?page=2", first);
            Assert.Contains("Trang 2 / 2", second);
        }
        finally { factory.BookingApi.ExtraAppointments = []; }
    }

    [Fact]
    public async Task Badge_summary_uses_authenticated_role_and_returns_confirmed_counts()
    {
        factory.DashboardApi.AppointmentBadge = 2;
        factory.DashboardApi.QueueBadge = 1;
        try
        {
            using HttpClient anonymous = CreateClient();
            Assert.Equal(HttpStatusCode.Redirect,
                (await anonymous.GetAsync("/dashboard/operational-summary")).StatusCode);
            using HttpClient patient = CreateClient();
            await LoginAsync(patient, "patient@mediqueue.test");
            string json = await (await patient.GetAsync("/dashboard/operational-summary"))
                .Content.ReadAsStringAsync();
            Assert.Contains("\"role\":\"Patient\"", json);
            Assert.Contains("\"appointmentBadge\":2", json);
            Assert.Contains("\"queueBadge\":1", json);
        }
        finally { factory.DashboardApi.AppointmentBadge = 0; factory.DashboardApi.QueueBadge = 0; }
    }

    [Fact]
    public async Task Patient_dashboard_has_empty_and_api_error_states()
    {
        using HttpClient client = CreateClient();
        await LoginAsync(client, "patient@mediqueue.test");
        factory.BookingApi.NoAppointments = true;
        try
        {
            string empty = await (await client.GetAsync("/dashboard")).Content.ReadAsStringAsync();
            Assert.Contains("Bạn chưa có lịch khám sắp tới", empty);
        }
        finally { factory.BookingApi.NoAppointments = false; }
        factory.BookingApi.ListUnavailable = true;
        try
        {
            string unavailable = await (await client.GetAsync("/dashboard")).Content.ReadAsStringAsync();
            Assert.Contains("Chưa tải đủ thông tin lịch khám", unavailable);
            Assert.DoesNotContain("Bạn chưa có lịch khám sắp tới", unavailable);
        }
        finally { factory.BookingApi.ListUnavailable = false; }
    }

    [Fact]
    public async Task Staff_dashboards_use_scoped_read_models_without_fake_counts()
    {
        using HttpClient doctor = CreateClient();
        await LoginAsync(doctor, "doctor@mediqueue.test");
        string doctorHtml = WebUtility.HtmlDecode(await (await doctor.GetAsync("/dashboard"))
            .Content.ReadAsStringAsync());
        Assert.Contains("Đã tiếp nhận, đang chờ", doctorHtml);
        Assert.Contains("Tập con của lượt đang chờ", doctorHtml);
        Assert.Contains("Tổng lịch hẹn ngày", doctorHtml);
        Assert.Contains("Phòng 101", doctorHtml);
        Assert.Contains("/queue-overview", doctorHtml);
        using HttpClient receptionist = CreateClient();
        await LoginAsync(receptionist, "receptionist@mediqueue.test");
        string receptionistHtml = WebUtility.HtmlDecode(await (await receptionist.GetAsync("/dashboard"))
            .Content.ReadAsStringAsync());
        Assert.Contains("Tổng lịch hẹn", receptionistHtml);
        Assert.Contains("/my-appointments", receptionistHtml);
        Assert.Contains("Mọi trạng thái", receptionistHtml);
        Assert.Contains("Bệnh nhân cần tiếp nhận", receptionistHtml);
        Assert.Contains("Hàng đợi theo bác sĩ", receptionistHtml);
        Assert.Contains("name=\"date\" type=\"date\"", receptionistHtml);
        Assert.Contains("<strong>0</strong>", receptionistHtml);
        using HttpClient admin = CreateClient();
        await LoginAsync(admin, "admin@mediqueue.test");
        string adminHtml = WebUtility.HtmlDecode(await (await admin.GetAsync("/dashboard"))
            .Content.ReadAsStringAsync());
        Assert.Contains("Phân bố trạng thái lịch hẹn", adminHtml);
        Assert.Contains("Tài nguyên toàn hệ thống", adminHtml);
        Assert.Contains("Tổng hợp theo bác sĩ", adminHtml);
        Assert.DoesNotContain(FakeAccountApiClient.SecretToken, doctorHtml + receptionistHtml + adminHtml);
    }

    [Fact]
    public async Task Receptionist_selected_date_scopes_summary_list_and_doctor_activity()
    {
        DateOnly date = new(2027, 1, 4);
        factory.BookingApi.StatusOverride = "Waiting";
        factory.BookingApi.QueueNumberOverride = 7;
        factory.DashboardApi.ActivityOverride = new([new(Guid.NewGuid(), "Bác sĩ An", "Nội khoa",
            "Phòng 101", null, 1, 1, 0, 0, 0, 1, 0, 0)], 1, 1, 12, date);
        try
        {
            using HttpClient receptionist = CreateClient();
            await LoginAsync(receptionist, "receptionist@mediqueue.test");
            string html = WebUtility.HtmlDecode(await (await receptionist.GetAsync("/dashboard?date=2027-01-04"))
                .Content.ReadAsStringAsync());
            Assert.Contains("value=\"2027-01-04\"", html);
            Assert.Contains("Nguyễn An", html);
            Assert.Contains("007", html);
            Assert.Contains("Hàng đợi theo bác sĩ", html);
            Assert.Contains("/queue-overview?doctorId=", html);
            Assert.DoesNotContain("Xem và tiếp nhận", html);
            Assert.Equal(date, factory.DashboardApi.LastSummaryDate);
            Assert.Equal(date, factory.DashboardApi.LastActivityDate);
            Assert.Equal(date, factory.BookingApi.LastQuery?.From);
            Assert.Equal(date, factory.BookingApi.LastQuery?.To);
            Assert.Equal(date, factory.BookingApi.LastCheckInQuery?.From);
            Assert.Equal(date, factory.BookingApi.LastCheckInQuery?.To);
        }
        finally
        {
            factory.BookingApi.StatusOverride = null;
            factory.BookingApi.QueueNumberOverride = null;
            factory.DashboardApi.ActivityOverride = null;
        }
    }

    [Fact]
    public async Task Admin_state_chart_reconciles_all_appointment_statuses_without_patient_names()
    {
        DateOnly date = new(2027, 1, 4);
        factory.DashboardApi.SummaryOverride = new("Admin", date, DateTimeOffset.UtcNow,
            0, 0, null, 7, 1, 2, 1, 1, 1, 1, 1, 0);
        factory.DashboardApi.ActivityOverride = new([new(Guid.NewGuid(), "Bác sĩ An", "Nội khoa",
            null, null, 7, 2, 1, 1, 1, 2, 1, 1)], 1, 1, 12, date);
        try
        {
            using HttpClient admin = CreateClient();
            await LoginAsync(admin, "admin@mediqueue.test");
            string html = WebUtility.HtmlDecode(await (await admin.GetAsync("/dashboard?date=2027-01-04"))
                .Content.ReadAsStringAsync());
            Assert.Contains("Phân bố trạng thái lịch hẹn", html);
            Assert.Contains("staff-state-chart__row", html);
            Assert.Contains("Tổng hợp theo bác sĩ", html);
            Assert.Contains("Bác sĩ An", html);
            int doctorSectionStart = html.IndexOf("id=\"admin-doctors-title\"", StringComparison.Ordinal);
            Assert.True(doctorSectionStart >= 0);
            int doctorSectionEnd = html.IndexOf("</section>", doctorSectionStart, StringComparison.Ordinal);
            Assert.True(doctorSectionEnd > doctorSectionStart);
            Assert.DoesNotContain("Nguyễn An", html[doctorSectionStart..doctorSectionEnd]);
            Assert.DoesNotContain("Tiếp nhận</a>", html);
            Assert.DoesNotContain("Số liệu trạng thái chưa đồng nhất", html);
        }
        finally { factory.DashboardApi.SummaryOverride = null; factory.DashboardApi.ActivityOverride = null; }
    }

    [Fact]
    public async Task Admin_dashboard_keeps_resource_area_when_activity_api_fails()
    {
        factory.DashboardApi.ActivityUnavailable = true;
        try
        {
            using HttpClient admin = CreateClient();
            await LoginAsync(admin, "admin@mediqueue.test");
            string html = WebUtility.HtmlDecode(await (await admin.GetAsync("/dashboard"))
                .Content.ReadAsStringAsync());
            Assert.Contains("Chưa thể tải hoạt động theo bác sĩ", html);
            Assert.Contains("Tài nguyên toàn hệ thống", html);
            Assert.Contains("Chưa có lịch hẹn trong ngày này", html);
            Assert.DoesNotContain("staff-state-chart__row", html);
        }
        finally { factory.DashboardApi.ActivityUnavailable = false; }
    }

    [Fact]
    public async Task Staff_dashboard_reports_appointment_query_failure_without_zero()
    {
        factory.DashboardApi.SummaryUnavailable = true;
        try
        {
            using HttpClient receptionist = CreateClient();
            await LoginAsync(receptionist, "receptionist@mediqueue.test");
            string html = WebUtility.HtmlDecode(await (await receptionist.GetAsync("/dashboard"))
                .Content.ReadAsStringAsync());
            Assert.Contains("Chưa tải được số lịch hẹn hôm nay", html);
            Assert.Contains("<strong>—</strong>", html);
        }
        finally { factory.DashboardApi.SummaryUnavailable = false; }
    }

    [Fact]
    public async Task Doctor_dashboard_reports_queue_failure_without_queue_statistics()
    {
        factory.QueueApi.Unavailable = true;
        try
        {
            using HttpClient doctor = CreateClient();
            await LoginAsync(doctor, "doctor@mediqueue.test");
            string html = WebUtility.HtmlDecode(await (await doctor.GetAsync("/dashboard"))
                .Content.ReadAsStringAsync());
            Assert.Contains("Chưa tải được hàng đợi hôm nay", html);
            Assert.DoesNotContain("Đã tiếp nhận, đang chờ", html);
        }
        finally { factory.QueueApi.Unavailable = false; }
    }

    [Theory]
    [InlineData("/css/dashboard-layout.css")]
    [InlineData("/css/dashboard.css")]
    [InlineData("/js/dashboard.js")]
    [InlineData("/fonts/BeVietnamPro-Regular.ttf")]
    [InlineData("/fonts/BeVietnamPro-Medium.ttf")]
    [InlineData("/fonts/BeVietnamPro-Bold.ttf")]
    public async Task Dashboard_asset_is_available(string path)
    {
        using HttpClient client = CreateClient();
        using HttpResponseMessage response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("admin@mediqueue.test", "/dashboard", "Tổng quan")]
    [InlineData("admin@mediqueue.test", "/Users", "Quản lý người dùng")]
    [InlineData("admin@mediqueue.test", "/Departments", "Quản lý chuyên khoa")]
    [InlineData("admin@mediqueue.test", "/Rooms", "Quản lý phòng khám")]
    [InlineData("admin@mediqueue.test", "/Doctors", "Quản lý bác sĩ")]
    [InlineData("admin@mediqueue.test", "/Patients", "Quản lý bệnh nhân")]
    [InlineData("doctor@mediqueue.test", "/Doctors/Profile", "Hồ sơ chuyên môn")]
    [InlineData("receptionist@mediqueue.test", "/Account/Profile", "Hồ sơ cá nhân")]
    [InlineData("patient@mediqueue.test", "/Account/Profile", "Hồ sơ cá nhân")]
    public async Task Sidebar_marks_exactly_one_current_navigation_item(
        string email,
        string path,
        string expectedLabel)
    {
        using HttpClient client = CreateClient();
        using HttpResponseMessage login = await LoginAsync(client, email);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);

        using HttpResponseMessage response = await client.GetAsync(path);
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        MatchCollection activeLinks = ActiveSidebarLinkRegex().Matches(html);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Match activeLink = Assert.Single(activeLinks.Cast<Match>());
        Assert.Equal(expectedLabel, activeLink.Groups[1].Value);
    }

    [Theory]
    [InlineData("dashboard401@mediqueue.test", "/account/login")]
    [InlineData("dashboard403@mediqueue.test", "/account/access-denied")]
    public async Task Dashboard_authentication_error_uses_safe_redirect(string email, string expectedLocation)
    {
        using HttpClient client = CreateClient();
        using HttpResponseMessage login = await LoginAsync(client, email);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);

        using HttpResponseMessage dashboard = await client.GetAsync("/dashboard");
        Assert.Equal(HttpStatusCode.Redirect, dashboard.StatusCode);
        Assert.Equal(expectedLocation, dashboard.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Dashboard_unavailable_renders_friendly_error_without_leaking_token()
    {
        using HttpClient client = CreateClient();
        using HttpResponseMessage login = await LoginAsync(client, "dashboardunavailable@mediqueue.test");
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);

        using HttpResponseMessage dashboard = await client.GetAsync("/dashboard");
        string html = WebUtility.HtmlDecode(await dashboard.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, dashboard.StatusCode);
        Assert.Contains("Chưa thể kết nối Dashboard", html, StringComparison.Ordinal);
        Assert.DoesNotContain(FakeAccountApiClient.SecretToken, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Dashboard_api_error_renders_vietnamese_message_without_server_details()
    {
        using HttpClient client = CreateClient();
        using HttpResponseMessage login = await LoginAsync(client, "dashboard500@mediqueue.test");
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);

        using HttpResponseMessage dashboard = await client.GetAsync("/dashboard");
        string html = WebUtility.HtmlDecode(await dashboard.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, dashboard.StatusCode);
        Assert.Contains("Chưa thể tải Dashboard", html, StringComparison.Ordinal);
        Assert.DoesNotContain("An error occurred", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Internal exception details", html, StringComparison.Ordinal);
        Assert.DoesNotContain(FakeAccountApiClient.SecretToken, html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/account/login")]
    [InlineData("/account/register")]
    public async Task Authenticated_user_cannot_return_to_public_auth_pages(string path)
    {
        using HttpClient client = CreateClient();
        using HttpResponseMessage login = await LoginAsync(client, "patient@mediqueue.test");
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);

        using HttpResponseMessage response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/dashboard", response.Headers.Location!.OriginalString);
    }

    private async Task<HttpResponseMessage> LoginAsync(HttpClient client, string email)
    {
        using HttpResponseMessage page = await client.GetAsync("/account/login");
        string html = await page.Content.ReadAsStringAsync();
        Match token = AntiforgeryRegex().Match(html);
        Assert.True(token.Success);
        return await client.PostAsync("/account/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = email,
            ["Password"] = "a-valid-password",
            ["__RequestVerificationToken"] = WebUtility.HtmlDecode(token.Groups[1].Value)
        }));
    }

    private HttpClient CreateClient() => factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false,
        HandleCookies = true
    });

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex AntiforgeryRegex();

    [GeneratedRegex("<a class=\"sidebar-link active\"[^>]*aria-current=\"page\"[^>]*>.*?<span class=\"sidebar-label\">(.*?)</span></a>", RegexOptions.Singleline)]
    private static partial Regex ActiveSidebarLinkRegex();
}
