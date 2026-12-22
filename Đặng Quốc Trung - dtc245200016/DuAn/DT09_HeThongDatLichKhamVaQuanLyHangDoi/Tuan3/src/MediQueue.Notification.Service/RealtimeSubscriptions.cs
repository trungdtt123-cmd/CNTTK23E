using System.Collections.Concurrent;
using MediQueue.Contracts.Appointments;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace MediQueue.Notification.Service;

public static class RealtimeGroups
{
    public static string Queue(Guid doctorId, DateOnly date) => $"queue:{doctorId:D}:{date:yyyy-MM-dd}";
    public static string Appointment(Guid id) => $"appointment:{id:D}";
    public const string StaffOperations = "staff:operations";
}

public sealed record RealtimeSubscription(string ConnectionId, string Group, string Token,
    Guid? DoctorId, DateOnly? ServiceDate, Guid? AppointmentId);

public sealed class RealtimeSubscriptions
{
    private readonly ConcurrentDictionary<(string ConnectionId, string Group), RealtimeSubscription> items = new();
    public void Add(RealtimeSubscription value) => items[(value.ConnectionId, value.Group)] = value;
    public void Remove(string connectionId, string group) => items.TryRemove((connectionId, group), out _);
    public void RemoveConnection(string connectionId)
    {
        foreach (var key in items.Keys.Where(k => k.ConnectionId == connectionId)) items.TryRemove(key, out _);
    }
    public RealtimeSubscription[] ForGroup(string group) => items.Values.Where(x => x.Group == group).ToArray();
    public RealtimeSubscription[] ForConnection(string connectionId) =>
        items.Values.Where(x => x.ConnectionId == connectionId).ToArray();
}

[Authorize]
public sealed class QueueHub(BackendAuthorizationClient backend, RealtimeSubscriptions subscriptions) : Hub
{
    private string Token => Context.GetHttpContext()?.Request.Headers.Authorization.ToString()[7..].Trim() ?? "";

    public async Task SubscribeStaffOperations()
    {
        if (!Context.User!.IsInRole("Admin") && !Context.User.IsInRole("Receptionist"))
            throw new HubException("Không được phép theo dõi hoạt động chung.");
        var profile = await backend.ProfileAsync(Token, Context.ConnectionAborted);
        if (profile?.Role is not ("Admin" or "Receptionist"))
            throw new HubException("Không được phép theo dõi hoạt động chung.");
        if (subscriptions.ForGroup(RealtimeGroups.StaffOperations).Any(x => x.ConnectionId == Context.ConnectionId)) return;
        await Groups.AddToGroupAsync(Context.ConnectionId, RealtimeGroups.StaffOperations, Context.ConnectionAborted);
        subscriptions.Add(new(Context.ConnectionId, RealtimeGroups.StaffOperations, Token, null, null, null));
    }

    public async Task SubscribeQueue(Guid doctorId, string date)
    {
        if (doctorId == Guid.Empty || !DateOnly.TryParseExact(date, "yyyy-MM-dd", out DateOnly serviceDate) ||
            serviceDate == DateOnly.MinValue || !IsStaff())
            throw new HubException("Không được phép theo dõi hàng đợi này.");
        if (!await backend.QueueAllowedAsync(Token, doctorId, serviceDate, Context.ConnectionAborted))
            throw new HubException("Không được phép theo dõi hàng đợi này.");
        string group = RealtimeGroups.Queue(doctorId, serviceDate);
        if (subscriptions.ForGroup(group).Count(x => x.ConnectionId == Context.ConnectionId) > 0) return;
        foreach (var old in subscriptions.ForConnection(Context.ConnectionId).Where(x => x.DoctorId.HasValue))
        {
            subscriptions.Remove(Context.ConnectionId, old.Group);
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, old.Group, Context.ConnectionAborted);
        }
        await Groups.AddToGroupAsync(Context.ConnectionId, group, Context.ConnectionAborted);
        subscriptions.Add(new(Context.ConnectionId, group, Token, doctorId, serviceDate, null));
    }

    public async Task UnsubscribeQueue(Guid doctorId, string date)
    {
        if (doctorId == Guid.Empty || !DateOnly.TryParseExact(date, "yyyy-MM-dd", out DateOnly serviceDate)) return;
        string group = RealtimeGroups.Queue(doctorId, serviceDate);
        subscriptions.Remove(Context.ConnectionId, group);
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, group, Context.ConnectionAborted);
    }

    public async Task SubscribeAppointment(Guid appointmentId)
    {
        if (appointmentId == Guid.Empty || !Context.User!.IsInRole("Patient") ||
            await backend.AppointmentAsync(Token, appointmentId, Context.ConnectionAborted) is null)
            throw new HubException("Không được phép theo dõi lịch khám này.");
        string group = RealtimeGroups.Appointment(appointmentId);
        if (subscriptions.ForGroup(group).Count(x => x.ConnectionId == Context.ConnectionId) > 0) return;
        if (subscriptions.ForConnection(Context.ConnectionId).Count(x => x.AppointmentId.HasValue) >= 10)
            throw new HubException("Đã đạt giới hạn lịch khám theo dõi trực tiếp.");
        await Groups.AddToGroupAsync(Context.ConnectionId, group, Context.ConnectionAborted);
        subscriptions.Add(new(Context.ConnectionId, group, Token, null, null, appointmentId));
    }

    public async Task UnsubscribeAppointment(Guid appointmentId)
    {
        if (appointmentId == Guid.Empty) return;
        string group = RealtimeGroups.Appointment(appointmentId);
        subscriptions.Remove(Context.ConnectionId, group);
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, group, Context.ConnectionAborted);
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        subscriptions.RemoveConnection(Context.ConnectionId);
        return base.OnDisconnectedAsync(exception);
    }

    private bool IsStaff() => Context.User!.IsInRole("Doctor") ||
        Context.User.IsInRole("Receptionist") || Context.User.IsInRole("Admin");
}

public sealed class RealtimeDispatcher(IHubContext<QueueHub> hub, RealtimeSubscriptions subscriptions,
    BackendAuthorizationClient backend)
{
    public async Task QueueChangedAsync(QueueChangedEvent message, CancellationToken ct)
    {
        string[] groups = [RealtimeGroups.Queue(message.DoctorId, message.ServiceDate),
            RealtimeGroups.Appointment(message.AppointmentId), RealtimeGroups.StaffOperations];
        foreach (RealtimeSubscription subscriber in groups.SelectMany(subscriptions.ForGroup)
            .DistinctBy(x => x.ConnectionId))
        {
            if (!await IsCurrentAsync(subscriber, ct)) continue;
            if (subscriber.Group == RealtimeGroups.StaffOperations)
            {
                await hub.Clients.Client(subscriber.ConnectionId).SendAsync("OperationsChanged", ct);
                continue;
            }
            await hub.Clients.Client(subscriber.ConnectionId).SendAsync("QueueChanged",
                new
                {
                    message.DoctorId,
                    message.ServiceDate,
                    message.AppointmentId,
                    message.QueueVersion,
                    message.OccurredAtUtc
                }, ct);
        }
    }

    public async Task AppointmentCancelledAsync(AppointmentCancelledEvent message, CancellationToken ct)
    {
        foreach (RealtimeSubscription subscriber in subscriptions.ForGroup(
            RealtimeGroups.Appointment(message.AppointmentId)).Concat(
                subscriptions.ForGroup(RealtimeGroups.Queue(message.DoctorId, message.ServiceDate))).Concat(
                subscriptions.ForGroup(RealtimeGroups.StaffOperations)).DistinctBy(x => x.ConnectionId))
        {
            if (!await IsCurrentAsync(subscriber, ct)) continue;
            if (subscriber.Group != RealtimeGroups.Appointment(message.AppointmentId))
            {
                await hub.Clients.Client(subscriber.ConnectionId).SendAsync("OperationsChanged", ct);
                continue;
            }
            await hub.Clients.Client(subscriber.ConnectionId).SendAsync("AppointmentCancelled",
                new { message.AppointmentId, message.OccurredAtUtc }, ct);
        }
    }

    private async Task<bool> IsCurrentAsync(RealtimeSubscription subscriber, CancellationToken ct)
    {
        var profile = await backend.ProfileAsync(subscriber.Token, ct);
        bool allowed = profile is not null && (subscriber.Group == RealtimeGroups.StaffOperations
            ? profile.Role is "Admin" or "Receptionist"
            : subscriber.AppointmentId is Guid appointmentId
            ? profile.Role == "Patient" &&
                await backend.AppointmentAsync(subscriber.Token, appointmentId, ct) is not null
            : subscriber.DoctorId is Guid doctorId && subscriber.ServiceDate is DateOnly date &&
                (profile.Role is "Doctor" or "Receptionist" or "Admin") &&
                await backend.QueueAllowedAsync(subscriber.Token, doctorId, date, ct));
        if (!allowed)
        {
            subscriptions.Remove(subscriber.ConnectionId, subscriber.Group);
            await hub.Groups.RemoveFromGroupAsync(subscriber.ConnectionId, subscriber.Group, ct);
            await hub.Clients.Client(subscriber.ConnectionId).SendAsync("SessionExpired", ct);
        }
        return allowed;
    }
}
