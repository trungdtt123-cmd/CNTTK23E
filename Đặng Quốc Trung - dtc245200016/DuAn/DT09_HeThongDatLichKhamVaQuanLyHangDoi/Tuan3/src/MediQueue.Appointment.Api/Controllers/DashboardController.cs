using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using MediQueue.Appointment.Api.Security;
using MediQueue.Appointment.Api.Services.Dashboard;
using MediQueue.Contracts.Dashboard;
using MediQueue.Domain.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediQueue.Appointment.Api.Controllers;

[ApiController]
[Route("api/dashboard")]
[Authorize]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class DashboardController(IDashboardService dashboardService,
    OperationalSummaryService operationalSummary) : ControllerBase
{
    // Chức năng: Lấy tổng quan hoạt động khám trong ngày.
    [HttpGet("operational-summary")]
    [ProducesResponseType<OperationalSummary>(StatusCodes.Status200OK)]
    public async Task<IActionResult> OperationalSummary([FromQuery] DateOnly? date, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(JwtRegisteredClaimNames.Sub), out Guid userId)) return Unauthorized();
        if (date == DateOnly.MaxValue) return BadRequest();
        string? role = User.FindFirstValue(JwtOptions.RoleClaim);
        if (role is null || !SystemRoles.All.Contains(role, StringComparer.Ordinal)) return Forbid();
        OperationalSummary? summary = await operationalSummary.GetAsync(userId, role, date, cancellationToken);
        return summary is null ? Forbid() : Ok(summary);
    }

    // Chức năng: Lấy hoạt động khám của bác sĩ theo ngày.
    [HttpGet("doctor-activity"), Authorize(Roles = "Admin,Receptionist")]
    [ProducesResponseType<DoctorDailyActivityPage>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DoctorActivity([FromQuery] DateOnly date, [FromQuery] int page,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(JwtRegisteredClaimNames.Sub), out Guid userId)) return Unauthorized();
        if (date == default || date == DateOnly.MaxValue || page < 1 || page > 10000) return BadRequest();
        string? role = User.FindFirstValue(JwtOptions.RoleClaim);
        DoctorDailyActivityPage? result = await operationalSummary.DoctorsAsync(userId, role ?? "", date, page,
            cancellationToken);
        return result is null ? Forbid() : Ok(result);
    }

    // Chức năng: Lấy dữ liệu bảng điều khiển của người dùng hiện tại.
    [HttpGet("me")]
    [ProducesResponseType<DashboardResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Me(CancellationToken cancellationToken)
    {
        string? subject = User.FindFirstValue(JwtRegisteredClaimNames.Sub);
        string? role = User.FindFirstValue(JwtOptions.RoleClaim);
        if (!Guid.TryParse(subject, out Guid userId))
        {
            return Unauthorized();
        }

        if (string.IsNullOrWhiteSpace(role) ||
            !SystemRoles.All.Contains(role, StringComparer.Ordinal))
        {
            return Forbid();
        }

        DashboardResponse? response = await dashboardService.GetForUserAsync(
            userId,
            role,
            cancellationToken);
        if (response is null)
        {
            return Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Không tìm thấy dữ liệu Dashboard",
                detail: "Tài khoản chưa có dữ liệu phù hợp để hiển thị Dashboard.");
        }

        Response.Headers.CacheControl = "no-store";
        Response.Headers.Pragma = "no-cache";
        return Ok(response);
    }
}
