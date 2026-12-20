namespace MediQueue.Infrastructure.Messaging;

public static class OutboxRetryPolicy
{
    public static DateTimeOffset NextAttempt(DateTimeOffset now, int retryCount, TimeSpan baseDelay,
        bool configurationFailure = false)
    {
        if (configurationFailure) return now.AddHours(1);
        int power = Math.Clamp(retryCount, 0, 8);
        double seconds = Math.Min(baseDelay.TotalSeconds * Math.Pow(2, power), 3600);
        return now.AddSeconds(seconds);
    }
}
