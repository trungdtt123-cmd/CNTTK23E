using MediQueue.Appointment.Api.Services;
using MediQueue.Appointment.Api.Services.Scheduling;
using MediQueue.Contracts.Scheduling;
using MediQueue.Domain.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediQueue.Appointment.Api.Controllers;

[ApiController, Route("api/doctor-schedules"), Authorize]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class DoctorSchedulesController(IDoctorScheduleService service) : ControllerBase
{
    // Chức năng: Lấy danh sách lịch làm việc của bác sĩ.
    [HttpGet, Authorize(Roles = SystemRoles.Admin + "," + SystemRoles.Receptionist)]
    public async Task<IActionResult> Index([FromQuery] DoctorScheduleQuery query, CancellationToken ct) =>
        Result(await service.ListAsync(query, ct));

    // Chức năng: Lấy lịch làm việc của bác sĩ hiện tại.
    [HttpGet("me"), Authorize(Roles = SystemRoles.Doctor)]
    public async Task<IActionResult> Mine([FromQuery] DoctorScheduleQuery query, CancellationToken ct) =>
        Result(await service.MineAsync(User, query, ct));

    // Chức năng: Lấy dữ liệu lựa chọn để quản lý lịch làm việc.
    [HttpGet("options"), Authorize(Roles = SystemRoles.Admin + "," + SystemRoles.Receptionist)]
    public async Task<IActionResult> Options(CancellationToken ct) => Result(await service.OptionsAsync(ct));

    // Chức năng: Lấy chi tiết lịch làm việc của bác sĩ.
    [HttpGet("{id:guid}"), Authorize(Roles = SystemRoles.Admin + "," + SystemRoles.Receptionist)]
    public async Task<IActionResult> Details(Guid id, CancellationToken ct) => Result(await service.GetAsync(id, ct));

    // Chức năng: Tạo lịch làm việc cho bác sĩ.
    [HttpPost, Authorize(Roles = SystemRoles.Admin)]
    public async Task<IActionResult> Create(SaveDoctorScheduleRequest request, CancellationToken ct)
    {
        AccountServiceResult<DoctorScheduleItem> result = await service.CreateAsync(User, request, ct);
        return result.Succeeded ? CreatedAtAction(nameof(Details), new { id = result.Value!.Id }, result.Value) : Problem(result.Error!);
    }

    // Chức năng: Cập nhật lịch làm việc của bác sĩ.
    [HttpPut("{id:guid}"), Authorize(Roles = SystemRoles.Admin)]
    public async Task<IActionResult> Update(Guid id, SaveDoctorScheduleRequest request, CancellationToken ct) =>
        Result(await service.UpdateAsync(User, id, request, ct));

    // Chức năng: Kích hoạt lịch làm việc của bác sĩ.
    [HttpPost("{id:guid}/activate"), Authorize(Roles = SystemRoles.Admin)]
    public async Task<IActionResult> Activate(Guid id, CancellationToken ct) => Result(await service.SetActiveAsync(User, id, true, ct));

    // Chức năng: Ngừng hoạt động lịch làm việc của bác sĩ.
    [HttpPost("{id:guid}/deactivate"), Authorize(Roles = SystemRoles.Admin)]
    public async Task<IActionResult> Deactivate(Guid id, CancellationToken ct) => Result(await service.SetActiveAsync(User, id, false, ct));

    private IActionResult Result<T>(AccountServiceResult<T> result) => result.Succeeded ? Ok(result.Value) : Problem(result.Error!);
    private IActionResult Result(AccountServiceResult result) => result.Succeeded ? NoContent() : Problem(result.Error!);
    private IActionResult Problem(AccountServiceError error) => error.ValidationErrors is null
        ? Problem(statusCode: error.StatusCode, title: error.Title, detail: error.Detail)
        : StatusCode(error.StatusCode, new ValidationProblemDetails(error.ValidationErrors.ToDictionary())
        { Status = error.StatusCode, Title = error.Title, Detail = error.Detail });
}
