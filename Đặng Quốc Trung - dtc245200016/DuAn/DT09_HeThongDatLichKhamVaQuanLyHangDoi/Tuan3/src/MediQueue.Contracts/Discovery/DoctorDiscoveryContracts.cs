namespace MediQueue.Contracts.Discovery;

public sealed record DoctorDiscoveryQuery(
    string? Keyword = null, Guid? DepartmentId = null, Guid? RoomId = null,
    DateOnly? Date = null, bool? HasAvailability = null, int Page = 1, int PageSize = 10);

public sealed record DiscoveryOption(Guid Id, string Name);
public sealed record DiscoverableDoctor(
    Guid DoctorId, string DisplayName, Guid DepartmentId, string DepartmentName,
    bool HasAvailability, DateTimeOffset? NextAvailableAtUtc, string? NextRoomName);
public sealed record DoctorDiscoveryPage(
    IReadOnlyList<DiscoverableDoctor> Items, int Page, int PageSize, int TotalCount, int TotalPages,
    IReadOnlyList<DiscoveryOption> Departments, IReadOnlyList<DiscoveryOption> Rooms);

public sealed record AvailableSlotsQuery(
    DateOnly? Date = null, DateOnly? FromDate = null, DateOnly? ToDate = null,
    Guid? RoomId = null, bool IncludeUnavailable = false, int Page = 1, int PageSize = 20);

public sealed record DiscoverableTimeSlot(
    Guid TimeSlotId, Guid DoctorId, string DoctorName, string DepartmentName,
    Guid RoomId, string RoomName, DateOnly AppointmentDate, TimeOnly StartTime,
    TimeOnly EndTime, int Capacity, int BookedCount, int RemainingCapacity,
    bool IsAvailable, bool HasCapacityInvariantViolation, string? RoomLocation = null);
public sealed record DoctorAvailableSlotsPage(
    Guid DoctorId, string DoctorName, string DepartmentName, DateOnly FromDate, DateOnly ToDate,
    IReadOnlyList<DiscoverableTimeSlot> Items, int Page, int PageSize, int TotalCount, int TotalPages);
