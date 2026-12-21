using Microsoft.Extensions.Options;

namespace MediQueue.Notification.Service;

public sealed class NotificationOptions
{
    public const string SectionName = "Notification";
    public bool ConsumerEnabled { get; set; }
    public Uri ApiBaseAddress { get; set; } = new("https://localhost:7101/");
    public string HostName { get; set; } = "127.0.0.1";
    public int Port { get; set; } = 5673;
    public string VirtualHost { get; set; } = "mediqueue";
    public string? UserName { get; set; }
    public string? Password { get; set; }
    public bool UseTls { get; set; }
    public ushort PrefetchCount { get; set; } = 1;
    public int RetrySeconds { get; set; } = 5;
}

public sealed class NotificationOptionsValidator : IValidateOptions<NotificationOptions>
{
    public ValidateOptionsResult Validate(string? name, NotificationOptions value)
    {
        var errors = new List<string>();
        if (!value.ApiBaseAddress.IsAbsoluteUri || value.ApiBaseAddress.Scheme != "https")
            errors.Add("Notification:ApiBaseAddress must be HTTPS.");
        if (string.IsNullOrWhiteSpace(value.HostName) || value.Port is < 1 or > 65535 ||
            string.IsNullOrWhiteSpace(value.VirtualHost))
            errors.Add("Notification RabbitMQ endpoint is invalid.");
        if (value.PrefetchCount is < 1 or > 20 || value.RetrySeconds is < 1 or > 60)
            errors.Add("Notification consumer limits are invalid.");
        if (value.ConsumerEnabled &&
            (string.IsNullOrWhiteSpace(value.UserName) || string.IsNullOrWhiteSpace(value.Password)))
            errors.Add("Notification RabbitMQ credentials are required when enabled.");
        if (value.ConsumerEnabled && !value.UseTls &&
            value.HostName is not "localhost" and not "127.0.0.1" and not "::1")
            errors.Add("Notification RabbitMQ requires TLS outside loopback.");
        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
