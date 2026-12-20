using Microsoft.Extensions.Options;

namespace MediQueue.Infrastructure.Messaging;

public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMq";
    public string HostName { get; set; } = "localhost";
    public int Port { get; set; } = 5672;
    public string VirtualHost { get; set; } = "mediqueue";
    public string? UserName { get; set; }
    public string? Password { get; set; }
    public bool UseTls { get; set; }
    public TimeSpan ConnectionTimeout { get; set; } = TimeSpan.FromSeconds(5);
    public TimeSpan PublisherConfirmTimeout { get; set; } = TimeSpan.FromSeconds(10);
    public TimeSpan RequestedHeartbeat { get; set; } = TimeSpan.FromSeconds(30);
    public TimeSpan NetworkRecoveryInterval { get; set; } = TimeSpan.FromSeconds(5);
    public bool DispatcherEnabled { get; set; }
    public int BatchSize { get; set; } = 20;
    public TimeSpan PollingInterval { get; set; } = TimeSpan.FromSeconds(5);
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(10);
}

public sealed class RabbitMqOptionsValidator : IValidateOptions<RabbitMqOptions>
{
    public ValidateOptionsResult Validate(string? name, RabbitMqOptions value)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(value.HostName)) errors.Add("RabbitMq:HostName is required.");
        if (value.Port is < 1 or > 65535) errors.Add("RabbitMq:Port is invalid.");
        if (string.IsNullOrWhiteSpace(value.VirtualHost)) errors.Add("RabbitMq:VirtualHost is required.");
        if (value.ConnectionTimeout < TimeSpan.FromSeconds(1) || value.ConnectionTimeout > TimeSpan.FromMinutes(1)) errors.Add("RabbitMq:ConnectionTimeout is outside the supported range.");
        if (value.PublisherConfirmTimeout < TimeSpan.FromSeconds(1) || value.PublisherConfirmTimeout > TimeSpan.FromMinutes(1)) errors.Add("RabbitMq:PublisherConfirmTimeout is outside the supported range.");
        if (value.RequestedHeartbeat < TimeSpan.FromSeconds(5) || value.RequestedHeartbeat > TimeSpan.FromMinutes(5)) errors.Add("RabbitMq:RequestedHeartbeat is outside the supported range.");
        if (value.NetworkRecoveryInterval < TimeSpan.FromSeconds(1) || value.NetworkRecoveryInterval > TimeSpan.FromMinutes(1)) errors.Add("RabbitMq:NetworkRecoveryInterval is outside the supported range.");
        if (value.BatchSize is < 1 or > 100) errors.Add("RabbitMq:BatchSize must be 1–100.");
        if (value.PollingInterval < TimeSpan.FromSeconds(1) || value.PollingInterval > TimeSpan.FromMinutes(1)) errors.Add("RabbitMq:PollingInterval is outside the supported range.");
        if (value.RetryDelay < TimeSpan.FromSeconds(1) || value.RetryDelay > TimeSpan.FromHours(1)) errors.Add("RabbitMq:RetryDelay is outside the supported range.");
        if (value.DispatcherEnabled)
        {
            if (string.IsNullOrWhiteSpace(value.UserName) || string.IsNullOrWhiteSpace(value.Password))
                errors.Add("RabbitMq credentials are required when the dispatcher is enabled.");
            if (!value.UseTls && !IsLoopback(value.HostName))
                errors.Add("RabbitMq:UseTls is required for non-loopback hosts.");
        }
        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }

    private static bool IsLoopback(string host) => host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
        host == "127.0.0.1" || host == "::1";
}
