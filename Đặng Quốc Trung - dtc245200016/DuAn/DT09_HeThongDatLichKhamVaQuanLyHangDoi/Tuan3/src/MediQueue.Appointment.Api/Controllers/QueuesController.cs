using MediQueue.Appointment.Api.Services.Queues;
using MediQueue.Domain.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediQueue.Appointment.Api.Controllers;

[ApiController, Route("queues"), Authorize(Roles = "Patient,Doctor,Receptionist,Admin")]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class QueuesController(IQueueQueryService service, IQueueCommandService commands) : ControllerBase
{
    // Chức năng: Gọi bệnh nhân tiếp theo của bác sĩ.
    [HttpPost("{doctorId:guid}/call-next"), Authorize(Roles = SystemRoles.Doctor)]
    public async Task<IActionResult> CallNext(Guid doctorId,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, CancellationToken ct)
    {
        if (!Guid.TryParseExact(idempotencyKey, "D", out Guid key) || key == Guid.Empty)
            return Problem(statusCode: 400, title: "Mã xác nhận không hợp lệ",
                detail: "Cần Idempotency-Key dạng UUID.", type: "urn:mediqueue:problem:invalid-idempotency-key");
        var result = await commands.CallNextAsync(User, doctorId, key, ct);
        return result.Succeeded ? Ok(result.Value) : Problem(statusCode: result.Error!.StatusCode,
            title: result.Error.Title, detail: result.Error.Detail,
            type: result.Error.Code is null ? null : $"urn:mediqueue:problem:{result.Error.Code}");
    }

    // Chức năng: Lấy danh sách bác sĩ để theo dõi hàng đợi.
    [HttpGet("doctors"), Authorize(Roles = "Doctor,Receptionist,Admin")]
    public async Task<IActionResult> Doctors(CancellationToken ct)
    {
        var result = await service.GetDoctorsAsync(User, ct);
        return result.Succeeded ? Ok(result.Value) : Problem(statusCode: result.Error!.StatusCode,
            title: result.Error.Title, detail: result.Error.Detail);
    }

    // Chức năng: Lấy trạng thái hàng đợi của bác sĩ theo ngày.
    [HttpGet("{doctorId:guid}")]
    public async Task<IActionResult> Get(Guid doctorId, [FromQuery] string? date,
        [FromQuery] Guid? appointmentId, CancellationToken ct)
    {
        DateOnly? parsedDate = null;
        if (date is not null)
        {
            if (!DateOnly.TryParseExact(date, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out DateOnly value))
                return Problem(statusCode: 400, title: "Ngày khám không hợp lệ",
                    detail: "Vui lòng dùng định dạng yyyy-MM-dd.", type: "urn:mediqueue:problem:invalid-date");
            parsedDate = value;
        }
        var result = await service.GetAsync(User, doctorId, parsedDate, appointmentId, ct);
        return result.Succeeded ? Ok(result.Value) : Problem(statusCode: result.Error!.StatusCode,
            title: result.Error.Title, detail: result.Error.Detail,
            type: result.Error.Code is null ? null : $"urn:mediqueue:problem:{result.Error.Code}");
    }
}
