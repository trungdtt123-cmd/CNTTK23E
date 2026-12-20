using Microsoft.Extensions.Options;

namespace MediQueue.Queue.Worker;

public sealed class QueueWorkerOptions
{
    public const string SectionName = "QueueWorker";
    public bool WorkerEnabled { get; set; }
    public ushort PrefetchCount { get; set; } = 1;
    public TimeSpan InitialConnectionRetryDelay { get; set; } = TimeSpan.FromSeconds(5);
    public TimeSpan ProcessingRetryDelay { get; set; } = TimeSpan.FromSeconds(5);
    public int MaxImmediateRetries { get; set; } = 5;
}

public sealed class QueueWorkerOptionsValidator : IValidateOptions<QueueWorkerOptions>
{
    public ValidateOptionsResult Validate(string? name, QueueWorkerOptions value)
    {
        var errors = new List<string>();
        if (value.PrefetchCount is < 1 or > 20) errors.Add("QueueWorker:PrefetchCount must be 1–20.");
        if (value.InitialConnectionRetryDelay < TimeSpan.FromSeconds(1) ||
            value.InitialConnectionRetryDelay > TimeSpan.FromMinutes(5))
            errors.Add("QueueWorker:InitialConnectionRetryDelay must be 1–300 seconds.");
        if (value.ProcessingRetryDelay < TimeSpan.FromSeconds(1) ||
            value.ProcessingRetryDelay > TimeSpan.FromMinutes(5))
            errors.Add("QueueWorker:ProcessingRetryDelay must be 1–300 seconds.");
        if (value.MaxImmediateRetries is < 1 or > 10)
            errors.Add("QueueWorker:MaxImmediateRetries must be 1–10.");
        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
