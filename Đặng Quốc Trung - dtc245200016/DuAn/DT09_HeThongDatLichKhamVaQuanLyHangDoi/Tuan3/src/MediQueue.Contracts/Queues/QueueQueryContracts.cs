namespace MediQueue.Contracts.Queues;

public sealed record QueueDoctorOptionDto(Guid DoctorId, string DoctorName, string DepartmentName);

public sealed record QueueVisitDto(Guid AppointmentId, Guid TimeSlotId, string Status,
    int? QueueNumber, int? PeopleAhead, string RoomName, DateTimeOffset StartAtUtc,
    DateTimeOffset? CheckedInAtUtc = null);

public sealed record QueueTicketDto(int QueueNumber, string Status, string RoomName,
    DateTimeOffset StartAtUtc, Guid? TicketId = null, Guid? AppointmentId = null,
    string? PatientName = null, DateTimeOffset? CheckedInAtUtc = null,
    DateTimeOffset? ServingAtUtc = null, bool CanCheckIn = false,
    bool CanMarkNoShow = false);

public sealed record QueueSummaryDto(Guid DoctorId, string DoctorName, string DepartmentName,
    DateOnly ServiceDate, int LastIssuedNumber, int? CurrentServingNumber,
    int WaitingCount, int ServingCount, int CompletedCount, int CancelledCount,
    int NoShowCount, long Version, DateTimeOffset SnapshotAtUtc,
    IReadOnlyList<QueueVisitDto> MyVisits, IReadOnlyList<QueueTicketDto> Tickets,
    int CheckedInCount = 0, bool CanCallNext = false);
