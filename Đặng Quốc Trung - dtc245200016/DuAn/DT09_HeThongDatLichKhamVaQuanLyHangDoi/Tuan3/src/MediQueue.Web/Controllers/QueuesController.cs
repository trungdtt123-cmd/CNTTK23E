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
    [HttpGet]
    public async Task<IActionResult> Index(Guid? doctorId, string? date, CancellationToken ct)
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
        if (!doctorId.HasValue)
            return View(new QueueOverviewViewModel(doctors, null, selectedDate, null, null));
        ApiClientResult<QueueSummaryDto> result = await api.GetAsync(session.AccessToken,
            doctorId.Value, selectedDate, null, ct);
        if (result.Problem?.StatusCode == HttpStatusCode.Unauthorized) return RedirectToAction("Login", "Account");
        if (result.Problem?.StatusCode == HttpStatusCode.Forbidden)
            return RedirectToAction("AccessDenied", "Account");
        return View(new QueueOverviewViewModel(doctors, doctorId, selectedDate, result.Value,
            result.Succeeded ? null : "Chưa tải được hàng đợi. Vui lòng thử lại."));
    }
}
