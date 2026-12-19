using System.Net;
using MediQueue.Contracts.Discovery;
using MediQueue.Web.Authentication;
using MediQueue.Web.Clients;
using MediQueue.Web.Models.ViewModels.Catalog;
using MediQueue.Web.Models.ViewModels.Discovery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediQueue.Web.Controllers;

[Authorize(Roles = "Patient"), Route("find-doctors")]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class FindDoctorsController(IDoctorDiscoveryApiClient api, IMvcAuthenticationService authentication) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index([FromQuery] DoctorDiscoveryQuery query, CancellationToken ct)
    {
        AuthenticationSession? session = await authentication.GetCurrentSessionAsync(HttpContext, ct);
        if (session is null) return Expired();
        ApiClientResult<DoctorDiscoveryPage> result = await api.SearchAsync(session.AccessToken, query, ct);
        return result.Succeeded ? View(new DoctorSearchViewModel(query, result.Value!)) : Failure(result.Problem!);
    }

    [HttpGet("{id:guid}/slots")]
    public async Task<IActionResult> Slots(Guid id, [FromQuery] AvailableSlotsQuery query, CancellationToken ct)
    {
        AuthenticationSession? session = await authentication.GetCurrentSessionAsync(HttpContext, ct);
        if (session is null) return Expired();
        ApiClientResult<DoctorAvailableSlotsPage> result = await api.SlotsAsync(session.AccessToken, id, query, ct);
        return result.Succeeded ? View(new DoctorSlotsViewModel(query, result.Value!)) : Failure(result.Problem!);
    }

    private IActionResult Expired()
    {
        TempData["WarningMessage"] = "Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.";
        return RedirectToAction("Login", "Account");
    }
    private IActionResult Failure(ApiProblem problem)
    {
        if (problem.StatusCode == HttpStatusCode.Unauthorized) return Expired();
        if (problem.StatusCode == HttpStatusCode.Forbidden) return RedirectToAction("AccessDenied", "Account");
        int status = (int)(problem.StatusCode ?? HttpStatusCode.ServiceUnavailable);
        Response.StatusCode = status;
        return View("~/Views/Shared/CatalogError.cshtml",
            new CatalogErrorViewModel(problem.Title, problem.Detail, status, "FindDoctors"));
    }
}
