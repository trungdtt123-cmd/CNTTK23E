namespace MediQueue.Contracts.Appointments;

public sealed record CreateAppointmentRequest(Guid TimeSlotId);

public sealed record AppointmentBookingResponse(
    Guid AppointmentId, Guid DoctorId, string DoctorName, string DepartmentName,
    string RoomName, Guid TimeSlotId, DateOnly AppointmentDate, TimeOnly StartTime,
    TimeOnly EndTime, string Status, int? QueueNumber);

public sealed record AppointmentBookingPreview(
    Guid TimeSlotId, Guid DoctorId, string DoctorName, string DepartmentName,
    string RoomName, DateOnly AppointmentDate, TimeOnly StartTime, TimeOnly EndTime,
    string PatientName, string? PatientPhone, int RemainingCapacity);

public sealed record TicketIssuanceRequested(
    Guid MessageId, Guid AppointmentId, Guid DoctorId, DateOnly ServiceDate,
    DateTimeOffset OccurredAtUtc, Guid CorrelationId, int Version = 1);
