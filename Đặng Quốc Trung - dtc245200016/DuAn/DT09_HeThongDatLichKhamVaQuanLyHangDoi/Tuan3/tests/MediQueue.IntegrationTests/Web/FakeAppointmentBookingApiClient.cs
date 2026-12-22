using System.Net;
using MediQueue.Contracts.Appointments;
using MediQueue.Web.Clients;

namespace MediQueue.IntegrationTests.Web;

public sealed class FakeAppointmentBookingApiClient : IAppointmentBookingApiClient
{
    public static readonly Guid SlotId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    public static readonly Guid AppointmentId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    public Guid? LastKey { get; private set; }
    public bool FailBooking { get; set; }
    public bool Unavailable { get; set; }
    public bool SlotUnavailable { get; set; }
    public bool ListUnavailable { get; set; }
    public bool NoAppointments { get; set; }
    public bool Cancelled { get; private set; }
    public string? StatusOverride { get; set; }
    public int? QueueNumberOverride { get; set; }
    public IReadOnlyList<AppointmentBookingResponse> ExtraAppointments { get; set; } = [];
    public AppointmentQuery? LastQuery { get; private set; }
    public AppointmentQuery? LastCheckInQuery { get; private set; }

    public Task<ApiClientResult<AppointmentBookingPreview>> PreviewAsync(string token, Guid slotId, CancellationToken ct) =>
        Task.FromResult(SlotUnavailable
            ? ApiClientResult<AppointmentBookingPreview>.Failure(new ApiProblem(HttpStatusCode.Conflict,
                "Khung giờ không khả dụng", "Khung giờ vừa hết chỗ.", new Dictionary<string, string[]>()))
            : Unavailable
            ? ApiClientResult<AppointmentBookingPreview>.Failure(ApiProblem.Unavailable())
            : ApiClientResult<AppointmentBookingPreview>.Success(new(slotId, Guid.NewGuid(), "Bác sĩ An",
                "Nội khoa", "Phòng 101", new(2027, 1, 4), new(8, 0), new(8, 30), "Nguyễn An", "0900000000", 1)));

    public Task<ApiClientResult<AppointmentBookingResponse>> BookAsync(string token, Guid slotId, Guid key, CancellationToken ct)
    {
        LastKey = key;
        if (Unavailable) return Task.FromResult(ApiClientResult<AppointmentBookingResponse>.Failure(ApiProblem.Unavailable()));
        if (FailBooking) return Task.FromResult(ApiClientResult<AppointmentBookingResponse>.Failure(
            new ApiProblem(HttpStatusCode.Conflict, "Khung giờ không khả dụng", "Khung giờ vừa hết chỗ.", new Dictionary<string, string[]>())));
        return GetAsync(token, AppointmentId, ct);
    }

    public Task<ApiClientResult<AppointmentBookingResponse>> GetAsync(string token, Guid appointmentId, CancellationToken ct) =>
        Task.FromResult(ApiClientResult<AppointmentBookingResponse>.Success(new(appointmentId, Guid.NewGuid(),
            "Bác sĩ An", "Nội khoa", "Phòng 101", SlotId, new(2027, 1, 4), new(8, 0), new(8, 30),
            StatusOverride ?? (Cancelled ? "Cancelled" : "PendingNumber"), QueueNumberOverride,
            CanCancel: !Cancelled && StatusOverride is null or "Waiting")));

    public async Task<ApiClientResult<AppointmentPage>> ListAsync(string token, AppointmentQuery query, CancellationToken ct)
    {
        LastQuery = query;
        if (query.Timeline == "checkin") LastCheckInQuery = query;
        if (ListUnavailable) return ApiClientResult<AppointmentPage>.Failure(ApiProblem.Unavailable());
        if (NoAppointments) return ApiClientResult<AppointmentPage>.Success(
            new AppointmentPage([], 0, query.Page, query.PageSize));
        AppointmentBookingResponse item = (await GetAsync(token, AppointmentId, ct)).Value!;
        DateTimeOffset now = DateTimeOffset.UtcNow;
        var matches = new[] { item }.Concat(ExtraAppointments)
            .Where(a => (!query.From.HasValue || a.AppointmentDate >= query.From.Value) &&
                (!query.To.HasValue || a.AppointmentDate <= query.To.Value) &&
                (query.Status is null || query.Status == a.Status) &&
                (query.Timeline is null || query.Timeline == "upcoming" &&
                    a.AppointmentDate >= DateOnly.FromDateTime(now.AddHours(7).DateTime) &&
                    a.Status is "PendingNumber" or "Waiting" or "Serving" ||
                    query.Timeline == "history" && a.Status is "Completed" or "Cancelled" or "NoShow" ||
                    query.Timeline == "attention" && (a.Status == "Serving" ||
                        a.Status == "Waiting" && a.CheckedInAtUtc.HasValue ||
                        a.Status is "PendingNumber" or "Waiting" &&
                        new DateTimeOffset(a.AppointmentDate.ToDateTime(a.EndTime), TimeSpan.FromHours(7)) > now) ||
                    query.Timeline == "checkin" && a.Status == "Waiting" && a.QueueNumber.HasValue &&
                        !a.CheckedInAtUtc.HasValue && a.AppointmentDate == DateOnly.FromDateTime(now.AddHours(7).DateTime)))
            .OrderBy(a => query.Timeline == "attention" ? a.Status == "Serving" ? 0 :
                a.Status == "Waiting" && a.CheckedInAtUtc.HasValue ? 1 : 2 : 0)
            .ThenBy(a => a.AppointmentDate).ThenBy(a => a.StartTime).ThenBy(a => a.AppointmentId).ToArray();
        return ApiClientResult<AppointmentPage>.Success(new AppointmentPage(
            matches.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToArray(),
            matches.Length, query.Page, query.PageSize));
    }

    public Task<ApiClientResult> CancelAsync(string token, Guid appointmentId, CancellationToken ct)
    {
        if (Unavailable) return Task.FromResult(ApiClientResult.Failure(ApiProblem.Unavailable()));
        Cancelled = true;
        return Task.FromResult(ApiClientResult.Success());
    }
}
