using MediQueue.Appointment.Api.Services;
using MediQueue.Appointment.Api.Services.Appointments;
using MediQueue.Appointment.Api.Services.Queues;
using MediQueue.Contracts.Appointments;
using MediQueue.Domain.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediQueue.Appointment.Api.Controllers;

[ApiController, Route("appointments"), Authorize]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class AppointmentsController(IAppointmentBookingService service, IAppointmentManagementService management,
    IQueueCommandService commands) : ControllerBase
{
    // Chức năng: Xem trước thông tin đặt lịch của khung giờ.
    [HttpGet("preview/{slotId:guid}"), Authorize(Roles = SystemRoles.Patient)]
    public async Task<IActionResult> Preview(Guid slotId, CancellationToken ct) =>
        Result(await service.PreviewAsync(User, slotId, ct));

    // Chức năng: Lấy danh sách lịch khám theo quyền truy cập.
    [HttpGet]
    public async Task<IActionResult> Index([FromQuery] AppointmentQuery query, CancellationToken ct) =>
        Result(await management.ListAsync(User, query, ct));

    // Chức năng: Lấy chi tiết lịch khám.
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Details(Guid id, CancellationToken ct) =>
        Result(await management.GetAsync(User, id, ct));

    // Chức năng: Tiếp nhận bệnh nhân đến khám.
    [HttpPost("{id:guid}/check-in"), Authorize(Roles = SystemRoles.Receptionist)]
    public async Task<IActionResult> CheckIn(Guid id, CancellationToken ct)
    {
        var result = await commands.CheckInAsync(User, id, ct);
        return Result(result);
    }

    // Chức năng: Hủy lịch khám.
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken ct)
    {
        AccountServiceResult<AppointmentCancelled> result = await management.CancelAsync(User, id, ct);
        return result.Succeeded ? NoContent() : Failure(result.Error!);
    }

    // Chức năng: Đặt lịch khám.
    [HttpPost, Authorize(Roles = SystemRoles.Patient)]
    public async Task<IActionResult> Create([FromBody] CreateAppointmentRequest request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, CancellationToken ct)
    {
        if (!Guid.TryParseExact(idempotencyKey, "D", out Guid key) || key == Guid.Empty)
            return BadRequest(new ValidationProblemDetails(new Dictionary<string, string[]>
            { ["Idempotency-Key"] = ["Cần mã xác nhận dạng UUID hợp lệ."] })
            { Status = 400, Title = "Mã xác nhận không hợp lệ", Type = "urn:mediqueue:problem:invalid-idempotency-key" });
        AccountServiceResult<AppointmentBookingResponse> result = await service.BookAsync(User, request, key, ct);
        if (!result.Succeeded) return Failure(result.Error!);
        Response.Headers.Location = $"/appointments/{result.Value!.AppointmentId:D}";
        return StatusCode(StatusCodes.Status201Created, result.Value);
    }

    private IActionResult Result<T>(AccountServiceResult<T> result) =>
        result.Succeeded ? Ok(result.Value) : Failure(result.Error!);
    private IActionResult Failure(AccountServiceError error) =>
        Problem(statusCode: error.StatusCode, title: error.Title, detail: error.Detail,
            type: error.Code is null ? null : $"urn:mediqueue:problem:{error.Code}");
}
