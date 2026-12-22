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
    // Chức năng: Lấy danh sách khung giờ khám.
    [HttpGet, Authorize(Roles = SystemRoles.Admin + "," + SystemRoles.Receptionist)]
    public async Task<IActionResult> Index([FromQuery] TimeSlotQuery query, CancellationToken ct) =>
        Result(await service.ListAsync(query, ct));

    // Chức năng: Lấy khung giờ khám của bác sĩ hiện tại.
    [HttpGet("me"), Authorize(Roles = SystemRoles.Doctor)]
    public async Task<IActionResult> Mine([FromQuery] TimeSlotQuery query, CancellationToken ct) =>
        Result(await service.MineAsync(User, query, ct));

    // Chức năng: Lấy chi tiết khung giờ khám.
    [HttpGet("{id:guid}"), Authorize(Roles = SystemRoles.Admin + "," + SystemRoles.Receptionist)]
    public async Task<IActionResult> Details(Guid id, CancellationToken ct) => Result(await service.GetAsync(id, ct));

    // Chức năng: Lấy dữ liệu lựa chọn để quản lý khung giờ.
    [HttpGet("options"), Authorize(Roles = SystemRoles.Admin + "," + SystemRoles.Receptionist)]
    public async Task<IActionResult> Options(CancellationToken ct) => Result(await service.OptionsAsync(ct));

    // Chức năng: Xem trước các khung giờ sẽ tạo.
    [HttpPost("preview"), Authorize(Roles = SystemRoles.Admin)]
    public async Task<IActionResult> Preview(TimeSlotGenerationRequest request, CancellationToken ct) =>
        Result(await service.PreviewAsync(request, ct));

    // Chức năng: Tạo tự động các khung giờ khám.
    [HttpPost("generate"), Authorize(Roles = SystemRoles.Admin)]
    public async Task<IActionResult> Generate(TimeSlotGenerationRequest request, CancellationToken ct) =>
        Result(await service.GenerateAsync(User, request, ct));

    // Chức năng: Cập nhật sức chứa của khung giờ khám.
    [HttpPut("{id:guid}/capacity"), Authorize(Roles = SystemRoles.Admin)]
    public async Task<IActionResult> Capacity(Guid id, UpdateTimeSlotCapacityRequest request, CancellationToken ct) =>
        Result(await service.UpdateCapacityAsync(User, id, request, ct));

    // Chức năng: Mở khung giờ khám để đặt lịch.
    [HttpPost("{id:guid}/open"), Authorize(Roles = SystemRoles.Admin)]
    public async Task<IActionResult> Open(Guid id, CancellationToken ct) => Result(await service.SetOpenAsync(User, id, true, ct));

    // Chức năng: Đóng khung giờ khám.
    [HttpPost("{id:guid}/close"), Authorize(Roles = SystemRoles.Admin)]
    public async Task<IActionResult> Close(Guid id, CancellationToken ct) => Result(await service.SetOpenAsync(User, id, false, ct));

    private IActionResult Result<T>(AccountServiceResult<T> result) => result.Succeeded ? Ok(result.Value) : Problem(result.Error!);
    private IActionResult Result(AccountServiceResult result) => result.Succeeded ? NoContent() : Problem(result.Error!);
    private IActionResult Problem(AccountServiceError error) => error.ValidationErrors is null
        ? Problem(statusCode: error.StatusCode, title: error.Title, detail: error.Detail)
        : StatusCode(error.StatusCode, new ValidationProblemDetails(error.ValidationErrors.ToDictionary())
        { Status = error.StatusCode, Title = error.Title, Detail = error.Detail });
}
