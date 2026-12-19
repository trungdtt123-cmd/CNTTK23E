using System.Net;
using MediQueue.Contracts.Scheduling;
using MediQueue.Web.Authentication;
using MediQueue.Web.Clients;
using MediQueue.Web.Models.ViewModels.Catalog;
using MediQueue.Web.Models.ViewModels.Scheduling;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediQueue.Web.Controllers;

[Authorize(Roles = "Admin,Doctor,Receptionist"), Route("DoctorSchedules")]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class DoctorSchedulesController(IDoctorSchedulesApiClient api, IMvcAuthenticationService authentication) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index([FromQuery] DoctorScheduleQuery query, CancellationToken ct)
    {
        if (User.IsInRole("Doctor")) return Forbid();
        AuthenticationSession? s = await Session(ct);
        if (s is null) return Expired();
        var r = await api.ListAsync(s.AccessToken, query, false, ct);
        if (!r.Succeeded) return Failure(r.Problem!);
        var options = await api.OptionsAsync(s.AccessToken, ct);
        return options.Succeeded ? View(new DoctorSchedulesIndexViewModel(query, r.Value!, options.Value!, User.IsInRole("Admin"), false)) : Failure(options.Problem!);
    }

    [HttpGet("Me"), Authorize(Roles = "Doctor")]
    public async Task<IActionResult> Me([FromQuery] DoctorScheduleQuery query, CancellationToken ct)
    {
        AuthenticationSession? s = await Session(ct);
        if (s is null) return Expired();
        var r = await api.ListAsync(s.AccessToken, query, true, ct);
        return r.Succeeded ? View("Index", new DoctorSchedulesIndexViewModel(query, r.Value!, new([], [], []), false, true)) : Failure(r.Problem!);
    }

    [HttpGet("Details/{id:guid}"), Authorize(Roles = "Admin,Receptionist")]
    public async Task<IActionResult> Details(Guid id, CancellationToken ct)
    {
        AuthenticationSession? s = await Session(ct);
        if (s is null) return Expired();
        var r = await api.GetAsync(s.AccessToken, id, ct);
        return r.Succeeded ? View(r.Value) : Failure(r.Problem!);
    }

    [HttpGet("Create"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Create(CancellationToken ct)
    {
        AuthenticationSession? s = await Session(ct);
        if (s is null) return Expired();
        var options = await api.OptionsAsync(s.AccessToken, ct);
        return options.Succeeded ? View(new DoctorScheduleFormViewModel { Options = options.Value! }) : Failure(options.Problem!);
    }

    [HttpPost("Create"), Authorize(Roles = "Admin"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(DoctorScheduleFormViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid || model.DoctorId == Guid.Empty || model.RoomId == Guid.Empty || model.EndTime <= model.StartTime)
        {
            ModelState.AddModelError(string.Empty, "Vui lòng chọn bác sĩ, phòng khám và khoảng giờ hợp lệ.");
            return await Form("Create", model, ct);
        }
        AuthenticationSession? s = await Session(ct);
        if (s is null) return Expired();
        var r = await api.CreateAsync(s.AccessToken, ToRequest(model), ct);
        if (!r.Succeeded)
        {
            if (Editable(r.Problem!)) { Apply(r.Problem!); return await Form("Create", model, ct); }
            return Failure(r.Problem!);
        }
        TempData["SuccessMessage"] = "Đã tạo lịch làm việc.";
        return RedirectToAction(nameof(Details), new { id = r.Value!.Id });
    }

    [HttpGet("Edit/{id:guid}"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Edit(Guid id, CancellationToken ct)
    {
        AuthenticationSession? s = await Session(ct);
        if (s is null) return Expired();
        var item = await api.GetAsync(s.AccessToken, id, ct);
        if (!item.Succeeded) return Failure(item.Problem!);
        var model = new DoctorScheduleFormViewModel
        {
            Id = id,
            DoctorId = item.Value!.DoctorId,
            RoomId = item.Value.RoomId,
            DayOfWeek = item.Value.DayOfWeek,
            StartTime = item.Value.StartTime,
            EndTime = item.Value.EndTime
        };
        return await Form("Edit", model, ct);
    }

    [HttpPost("Edit/{id:guid}"), Authorize(Roles = "Admin"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, DoctorScheduleFormViewModel model, CancellationToken ct)
    {
        if (id != model.Id) return BadRequest();
        if (!ModelState.IsValid || model.DoctorId == Guid.Empty || model.RoomId == Guid.Empty || model.EndTime <= model.StartTime)
        {
            ModelState.AddModelError(string.Empty, "Vui lòng chọn bác sĩ, phòng khám và khoảng giờ hợp lệ.");
            return await Form("Edit", model, ct);
        }
        AuthenticationSession? s = await Session(ct);
        if (s is null) return Expired();
        var r = await api.UpdateAsync(s.AccessToken, id, ToRequest(model), ct);
        if (!r.Succeeded)
        {
            if (Editable(r.Problem!)) { Apply(r.Problem!); return await Form("Edit", model, ct); }
            return Failure(r.Problem!);
        }
        TempData["SuccessMessage"] = "Đã cập nhật lịch làm việc.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost("{id:guid}/activate"), Authorize(Roles = "Admin"), ValidateAntiForgeryToken]
    public Task<IActionResult> Activate(Guid id, CancellationToken ct) => SetActive(id, true, ct);
    [HttpPost("{id:guid}/deactivate"), Authorize(Roles = "Admin"), ValidateAntiForgeryToken]
    public Task<IActionResult> Deactivate(Guid id, CancellationToken ct) => SetActive(id, false, ct);

    private async Task<IActionResult> SetActive(Guid id, bool active, CancellationToken ct)
    {
        AuthenticationSession? s = await Session(ct);
        if (s is null) return Expired();
        var r = await api.SetActiveAsync(s.AccessToken, id, active, ct);
        if (!r.Succeeded) return Failure(r.Problem!);
        TempData["SuccessMessage"] = active ? "Đã kích hoạt lịch làm việc." : "Đã ngừng lịch làm việc.";
        return RedirectToAction(nameof(Details), new { id });
    }

    private async Task<IActionResult> Form(string view, DoctorScheduleFormViewModel model, CancellationToken ct)
    {
        AuthenticationSession? s = await Session(ct);
        if (s is null) return Expired();
        var options = await api.OptionsAsync(s.AccessToken, ct);
        if (!options.Succeeded) return Failure(options.Problem!);
        model.Options = options.Value!;
        return View(view, model);
    }

    private static SaveDoctorScheduleRequest ToRequest(DoctorScheduleFormViewModel model) =>
        new(model.DoctorId, model.RoomId, model.DayOfWeek, model.StartTime, model.EndTime);
    private Task<AuthenticationSession?> Session(CancellationToken ct) => authentication.GetCurrentSessionAsync(HttpContext, ct);
    private IActionResult Expired() { TempData["WarningMessage"] = "Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại."; return RedirectToAction("Login", "Account"); }
    private IActionResult Failure(ApiProblem p)
    {
        if (p.StatusCode == HttpStatusCode.Unauthorized) return Expired();
        if (p.StatusCode == HttpStatusCode.Forbidden) return RedirectToAction("AccessDenied", "Account");
        int status = (int)(p.StatusCode ?? HttpStatusCode.ServiceUnavailable);
        Response.StatusCode = status;
        return View("~/Views/Shared/CatalogError.cshtml", new CatalogErrorViewModel(p.Title, p.Detail, status, "DoctorSchedules"));
    }
    private static bool Editable(ApiProblem p) => p.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict;
    private void Apply(ApiProblem p)
    {
        foreach (var pair in p.ValidationErrors)
            foreach (string message in pair.Value) ModelState.AddModelError(pair.Key, message);
        if (p.ValidationErrors.Count == 0) ModelState.AddModelError(string.Empty, p.Detail);
    }
}
