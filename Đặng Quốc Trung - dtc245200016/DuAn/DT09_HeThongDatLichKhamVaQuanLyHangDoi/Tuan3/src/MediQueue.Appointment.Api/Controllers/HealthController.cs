using MediQueue.Contracts.Health;
using MediQueue.Infrastructure.Messaging;
using MediQueue.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace MediQueue.Appointment.Api.Controllers;

[ApiController]
[Route("health")]
public sealed class HealthController : ControllerBase
{
    // Chức năng: Kiểm tra trạng thái hoạt động của API.
    [HttpGet]
    [ProducesResponseType<ServiceStatusResponse>(StatusCodes.Status200OK)]
    public ActionResult<ServiceStatusResponse> Get()
    {
        return Ok(new ServiceStatusResponse("MediQueue.Appointment.Api", "Healthy"));
    }

    // Chức năng: Kiểm tra trạng thái các dịch vụ phụ thuộc.
    [HttpGet("dependencies")]
    public async Task<IActionResult> Dependencies(
        [FromServices] MediQueueDbContext db,
        [FromServices] RabbitMqConnectionManager rabbit,
        [FromServices] IOptions<RabbitMqOptions> options,
        CancellationToken ct)
    {
        bool sql;
        try { sql = await db.Database.CanConnectAsync(ct); }
        catch (Exception ex) when (ex is not OperationCanceledException) { sql = false; }
        bool dispatcher = options.Value.DispatcherEnabled;
        bool broker = rabbit.IsConnected;
        var response = new
        {
            Status = sql && (!dispatcher || broker) ? "Healthy" : "Degraded",
            Database = sql ? "Connected" : "Unavailable",
            RabbitMq = dispatcher ? broker ? "Connected" : "Disconnected" : "Disabled",
            Dispatcher = dispatcher ? "Enabled" : "Disabled"
        };
        return StatusCode(response.Status == "Healthy" ? 200 : 503, response);
    }
}
