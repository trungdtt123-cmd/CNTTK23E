using System.Net;
using MediQueue.Contracts.Scheduling;
using MediQueue.Web.Authentication;
using MediQueue.Web.Clients;
using MediQueue.Web.Models.ViewModels.Catalog;
using MediQueue.Web.Models.ViewModels.Scheduling;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediQueue.Web.Controllers;

[Authorize(Roles = "Admin,Doctor,Receptionist"), Route("TimeSlots")]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class TimeSlotsController(ITimeSlotsApiClient api, IMvcAuthenticationService authentication) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index([FromQuery] TimeSlotQuery query, CancellationToken ct)
    {
        if (User.IsInRole("Doctor")) return Forbid();
        AuthenticationSession? session = await Session(ct);
        if (session is null) return Expired();
        var result = await api.ListAsync(session.AccessToken, query, false, ct);
        if (!result.Succeeded) return Failure(result.Problem!);
        var options = await api.OptionsAsync(session.AccessToken, ct);
        return options.Succeeded ? View(new TimeSlotsIndexViewModel(query, result.Value!, options.Value!, User.IsInRole("Admin"), false))
            : Failure(options.Problem!);
    }

    [HttpGet("Me"), Authorize(Roles = "Doctor")]
    public async Task<IActionResult> Me([FromQuery] TimeSlotQuery query, CancellationToken ct)
    {
        AuthenticationSession? session = await Session(ct);
        if (session is null) return Expired();
        var result = await api.ListAsync(session.AccessToken, query, true, ct);
        return result.Succeeded ? View("Index", new TimeSlotsIndexViewModel(query, result.Value!, new([], [], [], []), false, true))
            : Failure(result.Problem!);
    }

    [HttpGet("Details/{id:guid}"), Authorize(Roles = "Admin,Receptionist")]
    public async Task<IActionResult> Details(Guid id, CancellationToken ct)
    {
        AuthenticationSession? session = await Session(ct);
        if (session is null) return Expired();
        var result = await api.GetAsync(session.AccessToken, id, ct);
        return result.Succeeded ? View(result.Value) : Failure(result.Problem!);
    }

    [HttpGet("Generate"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Generate(CancellationToken ct) =>
        await Form(new GenerateTimeSlotsViewModel(), ct);

    [HttpPost("Preview"), Authorize(Roles = "Admin"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Preview(GenerateTimeSlotsViewModel model, CancellationToken ct)
    {
        if (!ValidateGeneration(model)) return await Form(model, ct);
        AuthenticationSession? session = await Session(ct);
        if (session is null) return Expired();
        var result = await api.PreviewAsync(session.AccessToken, ToRequest(model), ct);
        if (!result.Succeeded)
        {
            if (Editable(result.Problem!)) { Apply(result.Problem!); return await Form(model, ct); }
            return Failure(result.Problem!);
        }
        model.Preview = result.Value;
        return await Form(model, ct);
    }

    [HttpPost("Generate"), Authorize(Roles = "Admin"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Generate(GenerateTimeSlotsViewModel model, CancellationToken ct)
    {
        if (!ValidateGeneration(model)) return await Form(model, ct);
        AuthenticationSession? session = await Session(ct);
        if (session is null) return Expired();
        var result = await api.GenerateAsync(session.AccessToken, ToRequest(model), ct);
        if (!result.Succeeded)
        {
            if (Editable(result.Problem!)) { Apply(result.Problem!); return await Form(model, ct); }
            return Failure(result.Problem!);
        }
        TempData["SuccessMessage"] = $"Đã tạo {result.Value!.Created} khung giờ, bỏ qua {result.Value.SkippedExisting} khung giờ đã tồn tại.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet("Capacity/{id:guid}"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Capacity(Guid id, CancellationToken ct)
    {
        AuthenticationSession? session = await Session(ct);
        if (session is null) return Expired();
        var result = await api.GetAsync(session.AccessToken, id, ct);
        if (!result.Succeeded) return Failure(result.Problem!);
        TimeSlotItem slot = result.Value!;
        return View(new EditTimeSlotCapacityViewModel
        {
            Id = id,
            DoctorName = slot.DoctorName,
            StartAtUtc = slot.StartAtUtc,
            BookedCount = slot.BookedCount,
            Capacity = slot.Capacity,
            RowVersion = slot.RowVersion
        });
    }

    [HttpPost("Capacity/{id:guid}"), Authorize(Roles = "Admin"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Capacity(Guid id, EditTimeSlotCapacityViewModel model, CancellationToken ct)
    {
        if (id != model.Id) return BadRequest();
        if (!ModelState.IsValid) return View(model);
        AuthenticationSession? session = await Session(ct);
        if (session is null) return Expired();
        var result = await api.UpdateCapacityAsync(session.AccessToken, id, new(model.Capacity, model.RowVersion), ct);
        if (!result.Succeeded)
        {
            if (Editable(result.Problem!)) { Apply(result.Problem!); return View(model); }
            return Failure(result.Problem!);
        }
        TempData["SuccessMessage"] = "Đã cập nhật sức chứa.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost("{id:guid}/open"), Authorize(Roles = "Admin"), ValidateAntiForgeryToken]
    public Task<IActionResult> Open(Guid id, CancellationToken ct) => SetOpen(id, true, ct);
    [HttpPost("{id:guid}/close"), Authorize(Roles = "Admin"), ValidateAntiForgeryToken]
    public Task<IActionResult> Close(Guid id, CancellationToken ct) => SetOpen(id, false, ct);

    private async Task<IActionResult> SetOpen(Guid id, bool open, CancellationToken ct)
    {
        AuthenticationSession? session = await Session(ct);
        if (session is null) return Expired();
        var result = await api.SetOpenAsync(session.AccessToken, id, open, ct);
        if (!result.Succeeded) return Failure(result.Problem!);
        TempData["SuccessMessage"] = open ? "Đã mở khung giờ." : "Đã đóng khung giờ.";
        return RedirectToAction(nameof(Details), new { id });
    }

    private async Task<IActionResult> Form(GenerateTimeSlotsViewModel model, CancellationToken ct)
    {
        AuthenticationSession? session = await Session(ct);
        if (session is null) return Expired();
        var options = await api.OptionsAsync(session.AccessToken, ct);
        if (!options.Succeeded) return Failure(options.Problem!);
        model.Options = options.Value!;
        return View("Generate", model);
    }
    private bool ValidateGeneration(GenerateTimeSlotsViewModel model)
    {
        if (model.DoctorScheduleId == Guid.Empty || model.To < model.From ||
            model.To.DayNumber - model.From.DayNumber >= 30 ||
            model.DurationMinutes is not (15 or 20 or 30 or 45 or 60))
            ModelState.AddModelError(string.Empty, "Chọn lịch, khoảng ngày tối đa 30 ngày và thời lượng hợp lệ.");
        return ModelState.IsValid;
    }
    private static TimeSlotGenerationRequest ToRequest(GenerateTimeSlotsViewModel model) =>
        new(model.DoctorScheduleId, model.From, model.To, model.DurationMinutes, model.Capacity);
    private Task<AuthenticationSession?> Session(CancellationToken ct) => authentication.GetCurrentSessionAsync(HttpContext, ct);
    private IActionResult Expired() { TempData["WarningMessage"] = "Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại."; return RedirectToAction("Login", "Account"); }
    private IActionResult Failure(ApiProblem p)
    {
        if (p.StatusCode == HttpStatusCode.Unauthorized) return Expired();
        if (p.StatusCode == HttpStatusCode.Forbidden) return RedirectToAction("AccessDenied", "Account");
        int status = (int)(p.StatusCode ?? HttpStatusCode.ServiceUnavailable);
        Response.StatusCode = status;
        return View("~/Views/Shared/CatalogError.cshtml", new CatalogErrorViewModel(p.Title, p.Detail, status, "TimeSlots"));
    }
    private static bool Editable(ApiProblem p) => p.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict;
    private void Apply(ApiProblem p)
    {
        foreach (var pair in p.ValidationErrors)
            foreach (string message in pair.Value) ModelState.AddModelError(pair.Key, message);
        if (p.ValidationErrors.Count == 0) ModelState.AddModelError(string.Empty, p.Detail);
    }
}
