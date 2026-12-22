using System.Net;
using MediQueue.Contracts.Appointments;
using MediQueue.Web.Authentication;
using MediQueue.Web.Clients;
using MediQueue.Web.Models.ViewModels.Appointments;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediQueue.Web.Controllers;

[Authorize(Roles = "Patient,Doctor,Receptionist,Admin"), Route("my-appointments")]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class AppointmentsController(IAppointmentBookingApiClient api, IQueueApiClient queues,
    IMvcAuthenticationService authentication) : Controller
{
    [HttpGet("confirm/{slotId:guid}"), Authorize(Roles = "Patient")]
    public async Task<IActionResult> Confirm(Guid slotId, [FromQuery] Guid? doctorId,
        [FromQuery] DateOnly? date, CancellationToken ct)
    {
        AuthenticationSession? session = await authentication.GetCurrentSessionAsync(HttpContext, ct);
        if (session is null) return Expired();
        ApiClientResult<AppointmentBookingPreview> result = await api.PreviewAsync(session.AccessToken, slotId, ct);
        if (!result.Succeeded)
        {
            if (result.Problem!.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.NotFound)
            {
                Response.StatusCode = StatusCodes.Status409Conflict;
                return View(new AppointmentConfirmationViewModel
                {
                    TimeSlotId = slotId,
                    DoctorId = doctorId,
                    AppointmentDate = date,
                    ErrorMessage = "Khung giờ bạn chọn không còn khả dụng. Vui lòng chọn khung giờ khác."
                });
            }
            return Error(result.Problem);
        }
        return View(new AppointmentConfirmationViewModel
        {
            TimeSlotId = slotId,
            IdempotencyKey = Guid.NewGuid(),
            Preview = result.Value,
            DoctorId = result.Value!.DoctorId,
            AppointmentDate = result.Value.AppointmentDate
        });
    }

    [HttpPost("confirm", Name = "ConfirmAppointmentBooking"), Authorize(Roles = "Patient"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Confirm(AppointmentConfirmationViewModel model, CancellationToken ct)
    {
        if (model.TimeSlotId == Guid.Empty || model.IdempotencyKey == Guid.Empty)
            return BadRequest();
        AuthenticationSession? session = await authentication.GetCurrentSessionAsync(HttpContext, ct);
        if (session is null) return Expired();
        ApiClientResult<AppointmentBookingResponse> result = await api.BookAsync(
            session.AccessToken, model.TimeSlotId, model.IdempotencyKey, ct);
        if (result.Succeeded)
            return RedirectToAction(nameof(Details), new { id = result.Value!.AppointmentId });
        if (result.Problem!.StatusCode == HttpStatusCode.Unauthorized) return Expired();
        if (result.Problem.StatusCode == HttpStatusCode.Forbidden) return RedirectToAction("AccessDenied", "Account");
        ApiClientResult<AppointmentBookingPreview> preview = await api.PreviewAsync(session.AccessToken, model.TimeSlotId, ct);
        model.Preview = preview.Value;
        model.ErrorMessage = result.Problem.Detail;
        Response.StatusCode = result.Problem.IsUnavailable ? StatusCodes.Status503ServiceUnavailable :
            (int)(result.Problem.StatusCode ?? HttpStatusCode.BadGateway);
        return View(model);
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Details(Guid id, CancellationToken ct)
    {
        AuthenticationSession? session = await authentication.GetCurrentSessionAsync(HttpContext, ct);
        if (session is null) return Expired();
        ApiClientResult<AppointmentBookingResponse> result = await api.GetAsync(session.AccessToken, id, ct);
        if (!result.Succeeded) return Error(result.Problem!);
        if (!User.IsInRole("Patient") && !User.IsInRole("Receptionist"))
            return View(new AppointmentSuccessViewModel(result.Value!));
        ApiClientResult<MediQueue.Contracts.Queues.QueueSummaryDto> snapshot = await queues.GetAsync(
            session.AccessToken, result.Value!.DoctorId, result.Value.AppointmentDate,
            User.IsInRole("Patient") ? id : null, ct);
        if (snapshot.Problem?.StatusCode == HttpStatusCode.Unauthorized) return Expired();
        if (snapshot.Problem?.StatusCode == HttpStatusCode.Forbidden) return RedirectToAction("AccessDenied", "Account");
        return View(new AppointmentSuccessViewModel(result.Value, snapshot.Value,
            snapshot.Succeeded ? null : "Chưa tải được hàng đợi. Vui lòng thử lại."));
    }

    [HttpPost("{id:guid}/check-in"), Authorize(Roles = "Receptionist"), ValidateAntiForgeryToken]
    public async Task<IActionResult> CheckIn(Guid id, CancellationToken ct)
    {
        AuthenticationSession? session = await authentication.GetCurrentSessionAsync(HttpContext, ct);
        if (session is null) return Expired();
        ApiClientResult<MediQueue.Contracts.Queues.CheckInResponse> result = await queues.CheckInAsync(
            session.AccessToken, id, ct);
        if (result.Problem?.StatusCode == HttpStatusCode.Unauthorized) return Expired();
        if (result.Problem?.StatusCode == HttpStatusCode.Forbidden)
            return RedirectToAction("AccessDenied", "Account");
        if (result.Succeeded)
            TempData["SuccessMessage"] = result.Value!.AlreadyCheckedIn
                ? "Bệnh nhân đã được xác nhận có mặt trước đó." : "Đã xác nhận bệnh nhân có mặt.";
        else TempData["WarningMessage"] = result.Problem!.IsUnavailable
            ? "Chưa xác minh được kết quả tiếp nhận. Vui lòng làm mới trước khi thử lại."
            : result.Problem.Detail;
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpGet("")]
    public async Task<IActionResult> Index([FromQuery] AppointmentQuery query, CancellationToken ct)
    {
        AuthenticationSession? session = await authentication.GetCurrentSessionAsync(HttpContext, ct);
        if (session is null) return Expired();
        ApiClientResult<AppointmentPage> result = await api.ListAsync(session.AccessToken, query, ct);
        if (!result.Succeeded) return Error(result.Problem!);
        if (User.IsInRole("Patient") || User.IsInRole("Doctor"))
            return View(new AppointmentListViewModel(result.Value!, query));
        var doctors = await queues.DoctorsAsync(session.AccessToken, ct);
        if (doctors.Problem?.StatusCode == HttpStatusCode.Unauthorized) return Expired();
        if (doctors.Problem?.StatusCode == HttpStatusCode.Forbidden)
            return RedirectToAction("AccessDenied", "Account");
        return View(new AppointmentListViewModel(result.Value!, query, doctors.Value, !doctors.Succeeded));
    }

    [HttpPost("{id:guid}/cancel", Name = "CancelAppointment"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken ct)
    {
        AuthenticationSession? session = await authentication.GetCurrentSessionAsync(HttpContext, ct);
        if (session is null) return Expired();
        ApiClientResult result = await api.CancelAsync(session.AccessToken, id, ct);
        if (result.Succeeded)
        {
            TempData["SuccessMessage"] = "Lịch khám đã được hủy.";
            return RedirectToAction(nameof(Details), new { id });
        }
        if (result.Problem!.StatusCode == HttpStatusCode.Unauthorized) return Expired();
        if (result.Problem.StatusCode == HttpStatusCode.Forbidden) return RedirectToAction("AccessDenied", "Account");
        if (result.Problem.IsUnavailable)
            TempData["WarningMessage"] = "Chưa xác minh được kết quả hủy. Vui lòng kiểm tra lại trạng thái lịch trước khi thử lại.";
        else TempData["WarningMessage"] = result.Problem.Detail;
        return RedirectToAction(nameof(Details), new { id });
    }

    private IActionResult Expired()
    {
        TempData["WarningMessage"] = "Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.";
        return RedirectToAction("Login", "Account");
    }
    private IActionResult Error(ApiProblem problem)
    {
        if (problem.StatusCode == HttpStatusCode.Unauthorized) return Expired();
        if (problem.StatusCode == HttpStatusCode.Forbidden) return RedirectToAction("AccessDenied", "Account");
        Response.StatusCode = (int)(problem.StatusCode ?? HttpStatusCode.ServiceUnavailable);
        return View("~/Views/Shared/CatalogError.cshtml",
            new MediQueue.Web.Models.ViewModels.Catalog.CatalogErrorViewModel(problem.Title, problem.Detail,
                Response.StatusCode, "FindDoctors"));
    }
}
