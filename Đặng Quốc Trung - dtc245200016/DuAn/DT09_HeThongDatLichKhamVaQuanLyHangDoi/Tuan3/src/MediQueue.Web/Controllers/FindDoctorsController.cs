using System.Net;
using MediQueue.Contracts.Discovery;
using MediQueue.Web.Clients;
using MediQueue.Web.Models.ViewModels.Discovery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediQueue.Web.Controllers;

[Route("find-doctors")]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class FindDoctorsController(IDoctorDiscoveryApiClient api) : Controller
{
    [AllowAnonymous, HttpGet("")]
    public async Task<IActionResult> Index([FromQuery] DoctorDiscoveryQuery query, CancellationToken ct)
    {
        ApiClientResult<DoctorDiscoveryPage> result = await api.SearchAsync(null, query, ct);
        return result.Succeeded ? View(new DoctorSearchViewModel(query, result.Value!)) : Failure(result.Problem!);
    }

    [AllowAnonymous, HttpGet("{id:guid}"), HttpGet("{id:guid}/slots")]
    public async Task<IActionResult> Slots(Guid id, [FromQuery] AvailableSlotsQuery query, CancellationToken ct)
    {
        ApiClientResult<DoctorAvailableSlotsPage> result = await api.SlotsAsync(null, id, query, ct);
        return result.Succeeded ? View(new DoctorSlotsViewModel(query, result.Value!)) : Failure(result.Problem!);
    }

    private IActionResult Failure(ApiProblem problem)
    {
        int status = (int)(problem.StatusCode ?? HttpStatusCode.ServiceUnavailable);
        Response.StatusCode = status;
        return View("Error", status);
    }
}
