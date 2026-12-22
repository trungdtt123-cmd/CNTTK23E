using System.Net;
using System.Security.Claims;
using MediQueue.Contracts.Dashboard;
using MediQueue.Contracts.Appointments;
using MediQueue.Web.Authentication;
using MediQueue.Web.Clients;
using MediQueue.Web.Models.ViewModels.Dashboard;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediQueue.Web.Controllers;

[Authorize(Roles = "Admin,Doctor,Receptionist,Patient")]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class DashboardController(
    IDashboardApiClient dashboardApiClient,
    IAppointmentBookingApiClient appointments,
    IQueueApiClient queues,
    IMvcAuthenticationService authenticationService) : Controller
{
    [HttpGet("dashboard/operational-summary")]
    public async Task<IActionResult> OperationalSummary(CancellationToken cancellationToken)
    {
        AuthenticationSession? session = await authenticationService.GetCurrentSessionAsync(HttpContext, cancellationToken);
        if (session is null) return Unauthorized();
        ApiClientResult<OperationalSummary> result = await dashboardApiClient.GetOperationalSummaryAsync(
            session.AccessToken, null, cancellationToken);
        if (result.Problem?.StatusCode == HttpStatusCode.Unauthorized) return Unauthorized();
        if (result.Problem?.StatusCode == HttpStatusCode.Forbidden) return Forbid();
        if (!result.Succeeded) return StatusCode(StatusCodes.Status503ServiceUnavailable);
        if (result.Value!.Role != User.FindFirstValue(ClaimTypes.Role)) return Forbid();
        return Json(result.Value);
    }

    [HttpGet("dashboard")]
    public async Task<IActionResult> Index([FromQuery] int page, [FromQuery] DateOnly? date,
        [FromQuery] string? appointmentFilter, [FromQuery] int doctorPage,
        CancellationToken cancellationToken)
    {
        AuthenticationSession? session = await authenticationService.GetCurrentSessionAsync(
            HttpContext,
            cancellationToken);
        if (session is null)
        {
            return await EndSessionAsync(cancellationToken);
        }

        ApiClientResult<DashboardResponse> result = await dashboardApiClient.GetDashboardAsync(
            session.AccessToken,
            cancellationToken);
        if (!result.Succeeded)
        {
            return await HandleFailureAsync(result.Problem!, cancellationToken);
        }

        string? currentRole = User.FindFirstValue(ClaimTypes.Role);
        DashboardResponse dashboard = result.Value!;
        if (!string.Equals(currentRole, dashboard.Role, StringComparison.Ordinal))
        {
            await authenticationService.ClearLocalSessionAsync(HttpContext, cancellationToken);
            return RedirectToAction("AccessDenied", "Account");
        }

        if (dashboard.Role == "Patient" && dashboard.Patient is not null)
        {
            if (page < 1) page = 1;
            var upcoming = await appointments.ListAsync(session.AccessToken,
                new AppointmentQuery(null, null, null, null, null, null, null, Page: page, PageSize: 10, Timeline: "attention"), cancellationToken);
            var waiting = await appointments.ListAsync(session.AccessToken,
                new AppointmentQuery(null, null, "Waiting", null, null, null, null, PageSize: 1), cancellationToken);
            var completed = await appointments.ListAsync(session.AccessToken,
                new AppointmentQuery(null, null, "Completed", null, null, null, null, PageSize: 1), cancellationToken);
            if (new[] { upcoming.Problem, waiting.Problem, completed.Problem }
                .Any(problem => problem?.StatusCode == HttpStatusCode.Unauthorized))
                return await EndSessionAsync(cancellationToken);
            if (new[] { upcoming.Problem, waiting.Problem, completed.Problem }
                .Any(problem => problem?.StatusCode == HttpStatusCode.Forbidden))
                return RedirectToAction("AccessDenied", "Account");
            return View("Patient", new PatientDashboardViewModel(dashboard,
                upcoming.Value, upcoming.Value?.TotalCount,
                waiting.Value?.TotalCount, completed.Value?.TotalCount,
                !upcoming.Succeeded || !waiting.Succeeded || !completed.Succeeded));
        }

        DateOnly serviceDate = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).DateTime);
        if (dashboard.Role == "Doctor" && dashboard.Doctor?.DoctorId is Guid doctorId)
        {
            var queueTask = queues.GetAsync(session.AccessToken, doctorId, serviceDate, null, cancellationToken);
            var appointmentsTask = appointments.ListAsync(session.AccessToken,
                new AppointmentQuery(serviceDate, serviceDate, null, doctorId, null, null, null, PageSize: 1), cancellationToken);
            await Task.WhenAll(queueTask, appointmentsTask);
            var queue = await queueTask;
            var todayAppointments = await appointmentsTask;
            if (queue.Problem?.StatusCode == HttpStatusCode.Unauthorized ||
                todayAppointments.Problem?.StatusCode == HttpStatusCode.Unauthorized)
                return await EndSessionAsync(cancellationToken);
            if (queue.Problem?.StatusCode == HttpStatusCode.Forbidden ||
                todayAppointments.Problem?.StatusCode == HttpStatusCode.Forbidden)
                return RedirectToAction("AccessDenied", "Account");
            return View("Doctor", new DoctorDashboardViewModel(dashboard, serviceDate,
                queue.Value, todayAppointments.Value?.TotalCount,
                !queue.Succeeded, !todayAppointments.Succeeded));
        }
        if (dashboard.Role == "Receptionist" && dashboard.Receptionist is not null ||
            dashboard.Role == "Admin" && dashboard.Admin is not null)
        {
            if (date == DateOnly.MaxValue || page > 10000 || doctorPage > 10000) return BadRequest();
            if (page < 1) page = 1;
            if (doctorPage < 1) doctorPage = 1;
            DateOnly selectedDate = date ?? serviceDate;
            var summary = await dashboardApiClient.GetOperationalSummaryAsync(session.AccessToken,
                selectedDate, cancellationToken);
            var activity = await dashboardApiClient.GetDoctorActivityAsync(session.AccessToken,
                selectedDate, doctorPage, cancellationToken);
            string filter = appointmentFilter is "checkin" or "Waiting" or "Serving" or "Completed" or "closed"
                ? appointmentFilter : "all";
            var needsCheckIn = dashboard.Role == "Receptionist"
                ? await appointments.ListAsync(session.AccessToken,
                    new AppointmentQuery(selectedDate, selectedDate, null, null, null, null, null,
                        PageSize: 10, Timeline: "checkin"), cancellationToken)
                : null;
            var daily = dashboard.Role == "Receptionist"
                ? await appointments.ListAsync(session.AccessToken,
                    new AppointmentQuery(selectedDate, selectedDate,
                        filter is "all" or "checkin" or "closed" ? null : filter,
                        null, null, null, null, Page: page, PageSize: 8,
                        Timeline: filter is "checkin" or "closed" ? filter : null), cancellationToken)
                : null;
            if (summary.Problem?.StatusCode == HttpStatusCode.Unauthorized ||
                needsCheckIn?.Problem?.StatusCode == HttpStatusCode.Unauthorized ||
                daily?.Problem?.StatusCode == HttpStatusCode.Unauthorized ||
                activity.Problem?.StatusCode == HttpStatusCode.Unauthorized)
                return await EndSessionAsync(cancellationToken);
            if (summary.Problem?.StatusCode == HttpStatusCode.Forbidden ||
                needsCheckIn?.Problem?.StatusCode == HttpStatusCode.Forbidden ||
                daily?.Problem?.StatusCode == HttpStatusCode.Forbidden ||
                activity.Problem?.StatusCode == HttpStatusCode.Forbidden)
                return RedirectToAction("AccessDenied", "Account");
            if (summary.Value?.Role != dashboard.Role) summary = ApiClientResult<OperationalSummary>.Failure(ApiProblem.InvalidResponse());
            OperationalSummary? operations = summary.Value;
            if (activity.Value?.ServiceDate != selectedDate)
                activity = ApiClientResult<DoctorDailyActivityPage>.Failure(ApiProblem.InvalidResponse());
            return dashboard.Role == "Receptionist"
                ? View("Receptionist", new ReceptionistDashboardViewModel(dashboard, selectedDate,
                    operations?.TotalToday, operations?.WaitingToday,
                    operations?.ServingToday, operations?.CompletedToday, !summary.Succeeded || needsCheckIn?.Succeeded == false,
                    operations, needsCheckIn?.Value, daily?.Value, filter, activity.Value,
                    !activity.Succeeded, daily?.Succeeded == false))
                : View("Admin", new AdminDashboardViewModel(dashboard, selectedDate,
                    operations?.TotalToday, operations?.WaitingToday,
                    operations?.ServingToday, operations?.CompletedToday, !summary.Succeeded,
                    operations, activity.Value, !activity.Succeeded));
        }
        return dashboard.Role switch
        {
            "Admin" when dashboard.Admin is not null =>
                View("Admin", new AdminDashboardViewModel(dashboard, serviceDate)),
            "Doctor" when dashboard.Doctor is not null =>
                View("Doctor", new DoctorDashboardViewModel(dashboard, serviceDate)),
            "Receptionist" when dashboard.Receptionist is not null =>
                View("Receptionist", new ReceptionistDashboardViewModel(dashboard, serviceDate)),
            _ => View("Error", new DashboardStateViewModel(
                "Dashboard chưa sẵn sàng",
                "Dữ liệu trả về chưa phù hợp với vai trò của tài khoản.",
                "alert",
                "error",
                true))
        };
    }

    private async Task<IActionResult> HandleFailureAsync(
        ApiProblem problem,
        CancellationToken cancellationToken)
    {
        if (problem.StatusCode == HttpStatusCode.Unauthorized)
        {
            return await EndSessionAsync(cancellationToken);
        }

        if (problem.StatusCode == HttpStatusCode.Forbidden)
        {
            return RedirectToAction("AccessDenied", "Account");
        }

        return View("Error", new DashboardStateViewModel(
            problem.IsUnavailable ? "Chưa thể kết nối Dashboard" :
                (int?)problem.StatusCode >= 500 ? "Chưa thể tải Dashboard" : problem.Title,
            (int?)problem.StatusCode >= 500 && !problem.IsUnavailable
                ? "Dữ liệu đang tạm gián đoạn. Vui lòng thử lại sau."
                : problem.Detail,
            "alert",
            "error",
            true));
    }

    private async Task<IActionResult> EndSessionAsync(CancellationToken cancellationToken)
    {
        await authenticationService.ClearLocalSessionAsync(HttpContext, cancellationToken);
        TempData["WarningMessage"] = "Phiên đăng nhập đã hết hạn hoặc bị thu hồi. Vui lòng đăng nhập lại.";
        return RedirectToAction("Login", "Account");
    }
}
