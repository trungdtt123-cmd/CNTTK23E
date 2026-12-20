using MediQueue.Infrastructure.Messaging;
using Microsoft.Extensions.Options;

namespace MediQueue.Appointment.Api.Messaging;

public sealed class OutboxDispatcher(
    IServiceScopeFactory scopes,
    IOptions<RabbitMqOptions> options,
    ILogger<OutboxDispatcher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        RabbitMqOptions config = options.Value;
        if (!config.DispatcherEnabled)
        {
            logger.LogInformation("MediQueue outbox dispatcher is disabled");
            return;
        }
        logger.LogInformation("MediQueue outbox dispatcher started");
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using IServiceScope scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<OutboxDispatchCycle>().RunAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogWarning("Outbox dispatch cycle failed: {FailureType}", ex.GetType().Name);
            }
            try { await Task.Delay(config.PollingInterval, stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
        logger.LogInformation("MediQueue outbox dispatcher stopped");
    }
}
