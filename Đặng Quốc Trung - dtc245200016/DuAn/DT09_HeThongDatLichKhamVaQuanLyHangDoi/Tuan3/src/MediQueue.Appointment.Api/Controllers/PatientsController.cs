using MediQueue.Appointment.Api.Services;
using MediQueue.Appointment.Api.Services.Profiles;
using MediQueue.Contracts.Profiles;
using MediQueue.Domain.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediQueue.Appointment.Api.Controllers;

[ApiController, Route("api/patients"), Authorize]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class PatientsController(IPatientManagementService service) : ControllerBase
{
    // Chức năng: Lấy danh sách bệnh nhân.
    [HttpGet, Authorize(Roles = SystemRoles.Admin)]
    public async Task<IActionResult> Index([FromQuery] PatientListQuery query, CancellationToken token) => Result(await service.GetAsync(query, token));

    // Chức năng: Lấy chi tiết bệnh nhân.
    [HttpGet("{id:guid}"), Authorize(Roles = SystemRoles.Admin)]
    public async Task<IActionResult> Details(Guid id, CancellationToken token) => Result(await service.GetAsync(id, token));

    // Chức năng: Cập nhật hồ sơ bệnh nhân.
    [HttpPut("{id:guid}"), Authorize(Roles = SystemRoles.Admin)]
    public async Task<IActionResult> Update(Guid id, UpdatePatientProfileRequest request, CancellationToken token) => Result(await service.UpdateAsync(User, id, request, token));

    // Chức năng: Lấy hồ sơ bệnh nhân hiện tại.
    [HttpGet("me"), Authorize(Roles = SystemRoles.Patient)]
    public async Task<IActionResult> Me(CancellationToken token) => Result(await service.GetSelfAsync(User, token));

    private IActionResult Result<T>(AccountServiceResult<T> result) => result.Succeeded ? Ok(result.Value) : Problem(result.Error!);
    private IActionResult Problem(AccountServiceError error) => error.ValidationErrors is null
        ? Problem(statusCode: error.StatusCode, title: error.Title, detail: error.Detail)
        : StatusCode(error.StatusCode, new ValidationProblemDetails(error.ValidationErrors.ToDictionary()) { Status = error.StatusCode, Title = error.Title, Detail = error.Detail });
}
