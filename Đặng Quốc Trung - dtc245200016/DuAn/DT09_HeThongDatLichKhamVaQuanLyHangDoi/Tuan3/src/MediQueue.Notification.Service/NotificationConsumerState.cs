namespace MediQueue.Notification.Service;

public sealed class NotificationConsumerState
{
    private string status = "Disabled";
    public string Status => Volatile.Read(ref status);
    public void Set(string value) => Volatile.Write(ref status, value);
}
