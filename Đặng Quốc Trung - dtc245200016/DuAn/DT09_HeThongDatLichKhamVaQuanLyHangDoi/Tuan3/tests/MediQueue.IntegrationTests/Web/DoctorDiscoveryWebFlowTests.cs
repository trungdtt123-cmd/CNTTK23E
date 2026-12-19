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
    public async Task Anonymous_redirects_to_login()
    {
        using HttpClient anonymous = Client();
        Assert.Equal(HttpStatusCode.Redirect, (await anonymous.GetAsync("/find-doctors")).StatusCode);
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
