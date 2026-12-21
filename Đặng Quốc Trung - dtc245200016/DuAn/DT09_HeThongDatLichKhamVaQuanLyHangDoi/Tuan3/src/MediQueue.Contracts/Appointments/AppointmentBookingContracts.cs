namespace MediQueue.Contracts.Appointments;

public sealed record CreateAppointmentRequest(Guid TimeSlotId);

public sealed record AppointmentBookingResponse(
    Guid AppointmentId, Guid DoctorId, string DoctorName, string DepartmentName,
    string RoomName, Guid TimeSlotId, DateOnly AppointmentDate, TimeOnly StartTime,
    TimeOnly EndTime, string Status, int? QueueNumber,
    string? PatientName = null, string? RoomLocation = null,
    DateTimeOffset? CreatedAtUtc = null, DateTimeOffset? CancelledAtUtc = null,
    bool CanCancel = false, DateTimeOffset? CheckedInAtUtc = null);

public sealed record AppointmentQuery(DateOnly? From, DateOnly? To, string? Status,
    Guid? DoctorId, Guid? DepartmentId, Guid? RoomId, string? Search,
    int Page = 1, int PageSize = 20, string? Timeline = null);

public sealed record AppointmentPage(IReadOnlyList<AppointmentBookingResponse> Items,
    int TotalCount, int Page, int PageSize);

public sealed record AppointmentCancelled(Guid AppointmentId, bool AlreadyCancelled);

public sealed record AppointmentCancelledEvent(Guid MessageId, Guid AppointmentId,
    Guid DoctorId, DateOnly ServiceDate, DateTimeOffset OccurredAtUtc,
    Guid CorrelationId, int Version = 1);

public sealed record QueueChangedEvent(Guid MessageId, Guid AppointmentId,
    Guid DoctorId, DateOnly ServiceDate, int QueueNumber, long QueueVersion,
    DateTimeOffset OccurredAtUtc, Guid CorrelationId, int Version = 1);

public sealed record AppointmentBookingPreview(
    Guid TimeSlotId, Guid DoctorId, string DoctorName, string DepartmentName,
    string RoomName, DateOnly AppointmentDate, TimeOnly StartTime, TimeOnly EndTime,
    string PatientName, string? PatientPhone, int RemainingCapacity, string? RoomLocation = null);

public sealed record TicketIssuanceRequested(
    Guid MessageId, Guid AppointmentId, Guid DoctorId, DateOnly ServiceDate,
    DateTimeOffset OccurredAtUtc, Guid CorrelationId, int Version = 1);
