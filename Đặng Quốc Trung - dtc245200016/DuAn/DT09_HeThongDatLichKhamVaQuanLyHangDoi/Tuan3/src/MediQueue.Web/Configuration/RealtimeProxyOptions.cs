using Microsoft.Extensions.Options;

namespace MediQueue.Web.Configuration;

public sealed class RealtimeProxyOptions
{
    public const string SectionName = "RealtimeProxy";
    public Uri HubAddress { get; set; } = new("wss://localhost:7103/hubs/queues");
}

public sealed class RealtimeProxyOptionsValidator : IValidateOptions<RealtimeProxyOptions>
{
    public ValidateOptionsResult Validate(string? name, RealtimeProxyOptions value) =>
        value.HubAddress.IsAbsoluteUri && value.HubAddress.Scheme == "wss" &&
        value.HubAddress.AbsolutePath == "/hubs/queues" && string.IsNullOrEmpty(value.HubAddress.Query)
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail("RealtimeProxy:HubAddress must be an exact WSS hub route.");
}
