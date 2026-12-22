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
    // Chức năng: Tra cứu bác sĩ công khai.
    [HttpGet, AllowAnonymous]
    public async Task<IActionResult> Index([FromQuery] DoctorDiscoveryQuery query, CancellationToken ct) =>
        Result(await service.SearchAsync(query, ct));

    // Chức năng: Lấy các khung giờ còn chỗ của bác sĩ.
    [HttpGet("{id:guid}/slots"), AllowAnonymous]
    public async Task<IActionResult> Slots(Guid id, [FromQuery] AvailableSlotsQuery query, CancellationToken ct) =>
        Result(await service.SlotsAsync(id, query, ct));

    private IActionResult Result<T>(AccountServiceResult<T> result) => result.Succeeded ? Ok(result.Value) :
        Problem(statusCode: result.Error!.StatusCode, title: result.Error.Title, detail: result.Error.Detail);
}
