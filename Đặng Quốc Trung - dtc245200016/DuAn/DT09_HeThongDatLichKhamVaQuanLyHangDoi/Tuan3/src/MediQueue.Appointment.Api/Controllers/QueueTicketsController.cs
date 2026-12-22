using MediQueue.Appointment.Api.Services.Queues;
using MediQueue.Domain.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediQueue.Appointment.Api.Controllers;

[ApiController, Route("queue-tickets"), Authorize(Roles = SystemRoles.Doctor)]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class QueueTicketsController(IQueueCommandService commands) : ControllerBase
{
    // Chức năng: Hoàn thành lượt khám.
    [HttpPost("{ticketId:guid}/complete")]
    public async Task<IActionResult> Complete(Guid ticketId, CancellationToken ct)
    {
        var result = await commands.CompleteAsync(User, ticketId, ct);
        return Result(result);
    }

    // Chức năng: Xác nhận bệnh nhân vắng mặt khi đến lượt.
    [HttpPost("{ticketId:guid}/no-show")]
    public async Task<IActionResult> NoShow(Guid ticketId, CancellationToken ct)
    {
        var result = await commands.NoShowAsync(User, ticketId, ct);
        return Result(result);
    }

    private IActionResult Result(MediQueue.Appointment.Api.Services.AccountServiceResult<MediQueue.Contracts.Queues.QueueCommandResponse> result) =>
        result.Succeeded ? Ok(result.Value) : Problem(statusCode: result.Error!.StatusCode,
            title: result.Error.Title, detail: result.Error.Detail,
            type: result.Error.Code is null ? null : $"urn:mediqueue:problem:{result.Error.Code}");
}
