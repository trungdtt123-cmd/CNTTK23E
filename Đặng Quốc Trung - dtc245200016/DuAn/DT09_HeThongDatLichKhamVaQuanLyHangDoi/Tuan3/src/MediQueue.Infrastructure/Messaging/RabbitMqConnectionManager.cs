using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace MediQueue.Infrastructure.Messaging;

public sealed class RabbitMqConnectionManager(
    IOptions<RabbitMqOptions> options, ILogger<RabbitMqConnectionManager> logger) : IAsyncDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private IConnection? connection;

    public async Task<IConnection> GetAsync(CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            if (connection?.IsOpen == true) return connection;
            if (connection is not null)
            {
                IConnection old = connection;
                connection = null;
                await old.DisposeAsync();
            }
            RabbitMqOptions config = options.Value;
            var factory = new ConnectionFactory
            {
                HostName = config.HostName,
                Port = config.Port,
                VirtualHost = config.VirtualHost,
                UserName = config.UserName ?? string.Empty,
                Password = config.Password ?? string.Empty,
                RequestedConnectionTimeout = config.ConnectionTimeout,
                RequestedHeartbeat = config.RequestedHeartbeat,
                NetworkRecoveryInterval = config.NetworkRecoveryInterval,
                AutomaticRecoveryEnabled = true,
                TopologyRecoveryEnabled = true
            };
            factory.Ssl.Enabled = config.UseTls;
            connection = await factory.CreateConnectionAsync("MediQueue.OutboxDispatcher", ct);
            logger.LogInformation("RabbitMQ connection established for MediQueue outbox");
            return connection;
        }
        finally { gate.Release(); }
    }

    public bool IsConnected => connection?.IsOpen == true;

    public async ValueTask DisposeAsync()
    {
        await gate.WaitAsync();
        try { if (connection is not null) await connection.DisposeAsync(); }
        finally { gate.Release(); gate.Dispose(); }
    }
}
