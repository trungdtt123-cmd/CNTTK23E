using System.Net;
using System.Globalization;
using MediQueue.Contracts.Queues;
using MediQueue.Web.Authentication;
using MediQueue.Web.Clients;
using MediQueue.Web.Models.ViewModels.Queues;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediQueue.Web.Controllers;

[Authorize(Roles = "Doctor,Receptionist,Admin"), Route("queue-overview")]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class QueuesController(IQueueApiClient api, IMvcAuthenticationService authentication) : Controller
{
    [HttpPost("call-next"), Authorize(Roles = "Doctor"), ValidateAntiForgeryToken]
    public async Task<IActionResult> CallNext(Guid doctorId, DateOnly date, Guid idempotencyKey,
        CancellationToken ct)
    {
        if (doctorId == Guid.Empty || idempotencyKey == Guid.Empty) return BadRequest();
        AuthenticationSession? session = await authentication.GetCurrentSessionAsync(HttpContext, ct);
        if (session is null) return RedirectToAction("Login", "Account");
        ApiClientResult<QueueCommandResponse> result = await api.CallNextAsync(
            session.AccessToken, doctorId, idempotencyKey, ct);
        return Finish(result, doctorId, date,
            result.Value?.Outcome == "NoEligible" ? "Hiện chưa có bệnh nhân đủ điều kiện để gọi." :
            "Đã gọi bệnh nhân tiếp theo.", result.Problem?.IsUnavailable == true ? idempotencyKey : null);
    }

    [HttpPost("complete"), Authorize(Roles = "Doctor"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Complete(Guid doctorId, DateOnly date, Guid ticketId,
        CancellationToken ct)
    {
        if (doctorId == Guid.Empty || ticketId == Guid.Empty) return BadRequest();
        AuthenticationSession? session = await authentication.GetCurrentSessionAsync(HttpContext, ct);
        if (session is null) return RedirectToAction("Login", "Account");
        return Finish(await api.CompleteAsync(session.AccessToken, ticketId, ct), doctorId, date,
            "Đã hoàn thành lượt khám.");
    }

    [HttpPost("no-show"), Authorize(Roles = "Doctor"), ValidateAntiForgeryToken]
    public async Task<IActionResult> NoShow(Guid doctorId, DateOnly date, Guid ticketId,
        CancellationToken ct)
    {
        if (doctorId == Guid.Empty || ticketId == Guid.Empty) return BadRequest();
        AuthenticationSession? session = await authentication.GetCurrentSessionAsync(HttpContext, ct);
        if (session is null) return RedirectToAction("Login", "Account");
        return Finish(await api.NoShowAsync(session.AccessToken, ticketId, ct), doctorId, date,
            "Đã ghi nhận bệnh nhân vắng mặt.");
    }

    private IActionResult Finish(ApiClientResult<QueueCommandResponse> result,
        Guid doctorId, DateOnly date, string success, Guid? retryKey = null)
    {
        if (result.Problem?.StatusCode == HttpStatusCode.Unauthorized)
            return RedirectToAction("Login", "Account");
        if (result.Problem?.StatusCode == HttpStatusCode.Forbidden)
            return RedirectToAction("AccessDenied", "Account");
        if (result.Succeeded) TempData["SuccessMessage"] = success;
        else TempData["WarningMessage"] = result.Problem!.IsUnavailable
            ? "Chưa xác minh được kết quả thao tác. Vui lòng làm mới hàng đợi trước khi thử lại."
            : result.Problem.Detail;
        return RedirectToAction(nameof(Index), new { doctorId, date = date.ToString("yyyy-MM-dd"), retryKey });
    }

    [HttpGet]
    public async Task<IActionResult> Index(Guid? doctorId, string? date, Guid? retryKey, CancellationToken ct)
    {
        AuthenticationSession? session = await authentication.GetCurrentSessionAsync(HttpContext, ct);
        if (session is null) return RedirectToAction("Login", "Account");
        ApiClientResult<IReadOnlyList<QueueDoctorOptionDto>> options = await api.DoctorsAsync(session.AccessToken, ct);
        if (options.Problem?.StatusCode == HttpStatusCode.Unauthorized) return RedirectToAction("Login", "Account");
        if (options.Problem?.StatusCode == HttpStatusCode.Forbidden)
            return RedirectToAction("AccessDenied", "Account");
        if (!options.Succeeded)
            return View(new QueueOverviewViewModel([], doctorId, null, null,
                "Chưa tải được danh sách bác sĩ. Vui lòng thử lại."));
        IReadOnlyList<QueueDoctorOptionDto> doctors = options.Value!;
        if (User.IsInRole("Doctor")) doctorId = doctors.SingleOrDefault()?.DoctorId;
        DateOnly? selectedDate = null;
        if (!string.IsNullOrWhiteSpace(date))
        {
            if (!DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out DateOnly parsed))
                return View(new QueueOverviewViewModel(doctors, doctorId, null, null,
                    "Ngày khám không hợp lệ. Vui lòng chọn lại."));
            selectedDate = parsed;
        }
        selectedDate ??= DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).DateTime);
        if (!doctorId.HasValue)
            return View(new QueueOverviewViewModel(doctors, null, selectedDate, null, null));
        ApiClientResult<QueueSummaryDto> result = await api.GetAsync(session.AccessToken,
            doctorId.Value, selectedDate, null, ct);
        if (result.Problem?.StatusCode == HttpStatusCode.Unauthorized) return RedirectToAction("Login", "Account");
        if (result.Problem?.StatusCode == HttpStatusCode.Forbidden)
            return RedirectToAction("AccessDenied", "Account");
        return View(new QueueOverviewViewModel(doctors, doctorId, selectedDate, result.Value,
            result.Succeeded ? null : "Chưa tải được hàng đợi. Vui lòng thử lại.", retryKey));
    }
}
