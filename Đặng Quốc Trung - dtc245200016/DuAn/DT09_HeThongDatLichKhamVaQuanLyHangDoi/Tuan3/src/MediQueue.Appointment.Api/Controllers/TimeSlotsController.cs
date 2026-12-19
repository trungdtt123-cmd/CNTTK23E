using MediQueue.Appointment.Api.Services;
using MediQueue.Appointment.Api.Services.Scheduling;
using MediQueue.Contracts.Scheduling;
using MediQueue.Domain.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediQueue.Appointment.Api.Controllers;

[ApiController, Route("api/time-slots"), Authorize]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class TimeSlotsController(ITimeSlotService service) : ControllerBase
{
    [HttpGet, Authorize(Roles = SystemRoles.Admin + "," + SystemRoles.Receptionist)]
    public async Task<IActionResult> Index([FromQuery] TimeSlotQuery query, CancellationToken ct) =>
        Result(await service.ListAsync(query, ct));

    [HttpGet("me"), Authorize(Roles = SystemRoles.Doctor)]
    public async Task<IActionResult> Mine([FromQuery] TimeSlotQuery query, CancellationToken ct) =>
        Result(await service.MineAsync(User, query, ct));

    [HttpGet("{id:guid}"), Authorize(Roles = SystemRoles.Admin + "," + SystemRoles.Receptionist)]
    public async Task<IActionResult> Details(Guid id, CancellationToken ct) => Result(await service.GetAsync(id, ct));

    [HttpGet("options"), Authorize(Roles = SystemRoles.Admin + "," + SystemRoles.Receptionist)]
    public async Task<IActionResult> Options(CancellationToken ct) => Result(await service.OptionsAsync(ct));

    [HttpPost("preview"), Authorize(Roles = SystemRoles.Admin)]
    public async Task<IActionResult> Preview(TimeSlotGenerationRequest request, CancellationToken ct) =>
        Result(await service.PreviewAsync(request, ct));

    [HttpPost("generate"), Authorize(Roles = SystemRoles.Admin)]
    public async Task<IActionResult> Generate(TimeSlotGenerationRequest request, CancellationToken ct) =>
        Result(await service.GenerateAsync(User, request, ct));

    [HttpPut("{id:guid}/capacity"), Authorize(Roles = SystemRoles.Admin)]
    public async Task<IActionResult> Capacity(Guid id, UpdateTimeSlotCapacityRequest request, CancellationToken ct) =>
        Result(await service.UpdateCapacityAsync(User, id, request, ct));

    [HttpPost("{id:guid}/open"), Authorize(Roles = SystemRoles.Admin)]
    public async Task<IActionResult> Open(Guid id, CancellationToken ct) => Result(await service.SetOpenAsync(User, id, true, ct));

    [HttpPost("{id:guid}/close"), Authorize(Roles = SystemRoles.Admin)]
    public async Task<IActionResult> Close(Guid id, CancellationToken ct) => Result(await service.SetOpenAsync(User, id, false, ct));

    private IActionResult Result<T>(AccountServiceResult<T> result) => result.Succeeded ? Ok(result.Value) : Problem(result.Error!);
    private IActionResult Result(AccountServiceResult result) => result.Succeeded ? NoContent() : Problem(result.Error!);
    private IActionResult Problem(AccountServiceError error) => error.ValidationErrors is null
        ? Problem(statusCode: error.StatusCode, title: error.Title, detail: error.Detail)
        : StatusCode(error.StatusCode, new ValidationProblemDetails(error.ValidationErrors.ToDictionary())
        { Status = error.StatusCode, Title = error.Title, Detail = error.Detail });
}
