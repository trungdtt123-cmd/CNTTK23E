using MediQueue.Contracts.Queues;
using MediQueue.Web.Clients;

namespace MediQueue.IntegrationTests.Web;

public sealed class FakeQueueApiClient : IQueueApiClient
{
    public static readonly Guid DoctorId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
    public bool Unavailable { get; set; }
    public string VisitStatus { get; set; } = "PendingNumber";
    public int? VisitNumber { get; set; }

    public Task<ApiClientResult<IReadOnlyList<QueueDoctorOptionDto>>> DoctorsAsync(string token,
        CancellationToken ct) => Task.FromResult(ApiClientResult<IReadOnlyList<QueueDoctorOptionDto>>.Success(
            [new QueueDoctorOptionDto(DoctorId, "Bác sĩ An", "Nội khoa")]));

    public Task<ApiClientResult<QueueSummaryDto>> GetAsync(string token, Guid doctorId,
        DateOnly? date, Guid? appointmentId, CancellationToken ct) => Task.FromResult(Unavailable
        ? ApiClientResult<QueueSummaryDto>.Failure(ApiProblem.Unavailable())
        : ApiClientResult<QueueSummaryDto>.Success(new QueueSummaryDto(doctorId, "Bác sĩ An",
            "Nội khoa", date ?? new DateOnly(2027, 1, 4), 8, 5, 2, 1, 3, 1, 1, 12,
            DateTimeOffset.Parse("2027-01-04T01:00:00+00:00"),
            appointmentId.HasValue ? [new QueueVisitDto(appointmentId.Value,
                FakeAppointmentBookingApiClient.SlotId, VisitStatus, VisitNumber,
                VisitNumber.HasValue && VisitStatus == "Waiting" ? 1 : null,
                "Phòng 101", DateTimeOffset.Parse("2027-01-04T01:00:00+00:00"))] : [],
            [new QueueTicketDto(5, "Serving", "Phòng 101",
                DateTimeOffset.Parse("2027-01-04T01:00:00+00:00"))])));
}
