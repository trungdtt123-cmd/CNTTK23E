namespace MediQueue.Contracts.Dashboard;

public sealed record OperationalSummary(
    string Role, DateOnly ServiceDate, DateTimeOffset ServerTimeUtc,
    int AppointmentBadge, int QueueBadge, DateTimeOffset? NextExpiryAtUtc,
    int TotalToday, int PendingNumberToday, int WaitingToday,
    int CheckedInWaitingToday, int ServingToday, int CompletedToday,
    int CancelledToday, int NoShowToday, int NeedsCheckInToday,
    Guid? DoctorId = null);

public sealed record DoctorDailyActivity(Guid DoctorId, string DoctorName,
    string DepartmentName, string? ServingRoomName, int? CurrentServingNumber,
    int TotalAppointments, int WaitingAppointments, int ServingAppointments,
    int CompletedAppointments, int NoShowAppointments, int WaitingTickets,
    int CheckedInWaitingTickets, int CompletedTickets);

public sealed record DoctorDailyActivityPage(IReadOnlyList<DoctorDailyActivity> Items,
    int TotalCount, int Page, int PageSize, DateOnly ServiceDate);
