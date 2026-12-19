using MediQueue.Appointment.Api.Services;
using MediQueue.Appointment.Api.Services.Discovery;
using MediQueue.Contracts.Discovery;
using MediQueue.Domain.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediQueue.Appointment.Api.Controllers;

[ApiController, Route("doctors"), Authorize(Roles = SystemRoles.Patient)]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class DoctorDiscoveryController(IDoctorDiscoveryService service) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index([FromQuery] DoctorDiscoveryQuery query, CancellationToken ct) =>
        Result(await service.SearchAsync(query, ct));

    [HttpGet("{id:guid}/slots")]
    public async Task<IActionResult> Slots(Guid id, [FromQuery] AvailableSlotsQuery query, CancellationToken ct) =>
        Result(await service.SlotsAsync(id, query, ct));

    private IActionResult Result<T>(AccountServiceResult<T> result) => result.Succeeded ? Ok(result.Value) :
        Problem(statusCode: result.Error!.StatusCode, title: result.Error.Title, detail: result.Error.Detail);
}
