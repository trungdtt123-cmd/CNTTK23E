using MediQueue.Contracts.Queues;
using MediQueue.Web.Clients;

namespace MediQueue.IntegrationTests.Web;

public sealed class FakeQueueApiClient : IQueueApiClient
{
    public Task<ApiClientResult<CheckInResponse>> CheckInAsync(string token, Guid appointmentId,
        CancellationToken ct) => Task.FromResult(ApiClientResult<CheckInResponse>.Success(
            new(appointmentId, Guid.NewGuid(), DateTimeOffset.UtcNow, false, 13)));

    public Task<ApiClientResult<QueueCommandResponse>> CallNextAsync(string token, Guid doctorId,
        Guid idempotencyKey, CancellationToken ct)
    {
        LastCallNextKey = idempotencyKey;
        return Task.FromResult(CallNextUnavailable
            ? ApiClientResult<QueueCommandResponse>.Failure(ApiProblem.Unavailable())
            : ApiClientResult<QueueCommandResponse>.Success(new("NoEligible", null, null, null, 13, null)));
    }

    public Task<ApiClientResult<QueueCommandResponse>> CompleteAsync(string token, Guid ticketId,
        CancellationToken ct) => Task.FromResult(ApiClientResult<QueueCommandResponse>.Success(
            new("Completed", ticketId, null, 5, 14, DateTimeOffset.UtcNow)));

    public Task<ApiClientResult<QueueCommandResponse>> NoShowAsync(string token, Guid ticketId,
        CancellationToken ct) => Task.FromResult(ApiClientResult<QueueCommandResponse>.Success(
            new("NoShow", ticketId, null, 5, 14, DateTimeOffset.UtcNow)));

    public static readonly Guid DoctorId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
    public bool Unavailable { get; set; }
    public string VisitStatus { get; set; } = "PendingNumber";
    public int? VisitNumber { get; set; }
    public bool EnableCheckIn { get; set; }
    public bool EnableCallNext { get; set; }
    public bool CallNextUnavailable { get; set; }
    public Guid? LastCallNextKey { get; private set; }

    public Task<ApiClientResult<IReadOnlyList<QueueDoctorOptionDto>>> DoctorsAsync(string token,
        CancellationToken ct) => Task.FromResult(ApiClientResult<IReadOnlyList<QueueDoctorOptionDto>>.Success(
            [new QueueDoctorOptionDto(DoctorId, "Bác sĩ An", "Nội khoa")]));

    public Task<ApiClientResult<QueueSummaryDto>> GetAsync(string token, Guid doctorId,
        DateOnly? date, Guid? appointmentId, CancellationToken ct)
    {
        if (Unavailable) return Task.FromResult(ApiClientResult<QueueSummaryDto>.Failure(ApiProblem.Unavailable()));
        DateTimeOffset start = DateTimeOffset.Parse("2027-01-04T01:00:00+00:00");
        QueueTicketDto ticket = EnableCheckIn ? new(8, "Waiting", "Phòng 101", start,
            Guid.NewGuid(), FakeAppointmentBookingApiClient.AppointmentId, "Nguyễn An",
            CanCheckIn: true) : EnableCallNext ? new(8, "Waiting", "Phòng 101", start,
            Guid.NewGuid(), FakeAppointmentBookingApiClient.AppointmentId, "Nguyễn An",
            CheckedInAtUtc: start) : new(5, "Serving", "Phòng 101", start,
            Guid.NewGuid(), FakeAppointmentBookingApiClient.AppointmentId, "Nguyễn An",
            CheckedInAtUtc: start, ServingAtUtc: start);
        var summary = new QueueSummaryDto(doctorId, "Bác sĩ An", "Nội khoa",
            date ?? new DateOnly(2027, 1, 4), 8, EnableCheckIn || EnableCallNext ? null : 5,
            EnableCheckIn || EnableCallNext ? 1 : 2, EnableCheckIn || EnableCallNext ? 0 : 1,
            3, 1, 1, 12, start,
            appointmentId.HasValue ? [new QueueVisitDto(appointmentId.Value,
                FakeAppointmentBookingApiClient.SlotId, VisitStatus, VisitNumber,
                VisitNumber.HasValue && VisitStatus == "Waiting" ? 1 : null,
                "Phòng 101", start)] : [], [ticket],
            EnableCallNext ? 1 : 0, EnableCallNext);
        return Task.FromResult(ApiClientResult<QueueSummaryDto>.Success(summary));
    }
}
